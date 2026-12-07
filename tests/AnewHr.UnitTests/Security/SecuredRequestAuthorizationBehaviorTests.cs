using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;

namespace AnewHr.UnitTests.Security;

/// <summary>Spec 0002, AC-9: a secured request reaches its handler only when the role check passes.</summary>
public sealed class SecuredRequestAuthorizationBehaviorTests
{
    public sealed record HrOnlyRequest : IRequest<string>, ISecuredRequest
    {
        public string[] Roles => [Application.Common.Security.Roles.HrManager];
    }

    public sealed record OpenRequest : IRequest<string>, IAnonymousRequest;

    public sealed record UndeclaredRequest : IRequest<string>;

    public sealed record CodeStepRequest : IRequest<string>, ISecuredRequest, ISecondFactorStepRequest
    {
        public string[] Roles => Application.Common.Security.Roles.AnySignedIn;

        public SessionStage[] PendingStages => [SessionStage.PendingSecondFactor];
    }

    public sealed record AdminRequest : IRequest<string>, ISecuredRequest
    {
        public string[] Roles => [Application.Common.Security.Roles.Admin];
    }

    private static readonly TimeProvider Clock = TimeProvider.System;

    /// <summary>A store holding a live session for the signed-in user, as after a real sign-in.</summary>
    private static InMemoryIdentityStore StoreWithLiveSessionOf(ICurrentUser user)
    {
        var store = new InMemoryIdentityStore();
        if (user is { SessionId: { } sessionId, TenantId: { } tenantId, UserId: { } userId })
        {
            store.Sessions.Add(new Session(sessionId, tenantId, userId, "hash", Clock.GetUtcNow()));
        }

        return store;
    }

    private static Task<(bool Reached, Exception? Error)> SendAsync<TRequest>(TRequest request, ICurrentUser user)
        where TRequest : IRequest<string> =>
        SendAsync(request, user, StoreWithLiveSessionOf(user));

    private static async Task<(bool Reached, Exception? Error)> SendAsync<TRequest>(TRequest request, ICurrentUser user, InMemoryIdentityStore store)
        where TRequest : IRequest<string>
    {
        bool reached = false;
        var behavior = new SecuredRequestAuthorizationBehavior<TRequest, string>(user, store, new IntegrationCaller(), Clock);
        try
        {
            await behavior.Handle(request, _ => { reached = true; return Task.FromResult("handled"); }, TestContext.Current.CancellationToken);
            return (reached, null);
        }
        catch (Exception exception)
        {
            return (reached, exception);
        }
    }

    [Fact]
    public async Task Role_listed_by_the_request_reaches_the_handler()
    {
        (bool reached, Exception? error) = await SendAsync(new HrOnlyRequest(), FakeCurrentUser.As(Role.HrManager));
        error.ShouldBeNull();
        reached.ShouldBeTrue();
    }

    [Fact]
    public async Task Role_not_listed_is_refused_before_the_handler()
    {
        (bool reached, Exception? error) = await SendAsync(new HrOnlyRequest(), FakeCurrentUser.As(Role.Employee));
        error.ShouldBeOfType<AccessDeniedException>();
        reached.ShouldBeFalse();
    }

    [Fact]
    public async Task Admin_is_no_superuser_and_is_refused_where_not_listed()
    {
        // nArchitecture's AuthorizationBehavior lets "Admin" pass everything; ours must not (plan 0002, Risks).
        (bool reached, Exception? error) = await SendAsync(new HrOnlyRequest(), FakeCurrentUser.As(Role.Admin));
        error.ShouldBeOfType<AccessDeniedException>();
        reached.ShouldBeFalse();
    }

    [Fact]
    public async Task Secured_request_without_session_is_refused_as_unauthenticated()
    {
        (bool reached, Exception? error) = await SendAsync(new HrOnlyRequest(), FakeCurrentUser.Nobody);
        error.ShouldBeOfType<AuthenticationFailedException>().Code.ShouldBe(AuthenticationFailedException.SessionRequired);
        reached.ShouldBeFalse();
    }

    [Fact]
    public async Task Anonymous_request_reaches_the_handler_without_session()
    {
        (bool reached, Exception? error) = await SendAsync(new OpenRequest(), FakeCurrentUser.Nobody);
        error.ShouldBeNull();
        reached.ShouldBeTrue();
    }

    [Fact]
    public async Task Undeclared_request_is_refused_even_for_a_signed_in_admin()
    {
        (bool reached, Exception? error) = await SendAsync(new UndeclaredRequest(), FakeCurrentUser.As(Role.Admin));
        error.ShouldBeOfType<AccessDeniedException>();
        reached.ShouldBeFalse();
    }

    [Fact]
    public async Task Ended_session_is_refused_even_with_a_valid_role()
    {
        // Review round 1, M-3: an access token must not outlive sign-out.
        FakeCurrentUser user = FakeCurrentUser.As(Role.HrManager);
        InMemoryIdentityStore store = StoreWithLiveSessionOf(user);
        store.Sessions.Single().End(Clock.GetUtcNow());

        (bool reached, Exception? error) = await SendAsync(new HrOnlyRequest(), user, store);

        error.ShouldBeOfType<AuthenticationFailedException>().Code.ShouldBe(AuthenticationFailedException.SessionEnded);
        reached.ShouldBeFalse();
    }

    [Fact]
    public async Task Unknown_session_is_refused()
    {
        FakeCurrentUser user = FakeCurrentUser.As(Role.HrManager);

        (bool reached, Exception? error) = await SendAsync(new HrOnlyRequest(), user, new InMemoryIdentityStore());

        error.ShouldBeOfType<AuthenticationFailedException>().Code.ShouldBe(AuthenticationFailedException.SessionEnded);
        reached.ShouldBeFalse();
    }

    private static InMemoryIdentityStore StoreWithPendingSessionOf(ICurrentUser user, SessionStage stage)
    {
        var store = new InMemoryIdentityStore();
        store.Sessions.Add(new Session(user.SessionId!.Value, user.TenantId!.Value, user.UserId!.Value, "hash", Clock.GetUtcNow(), stage));
        return store;
    }

    [Theory]
    [InlineData(SessionStage.PendingSecondFactor)]
    [InlineData(SessionStage.PendingEnrolment)]
    public async Task Pending_session_is_refused_an_unmarked_request_even_for_its_role(SessionStage stage)
    {
        // Spec 0004, AC-1 and AC-3: after the password, nothing but the second step is reachable.
        FakeCurrentUser user = FakeCurrentUser.As(Role.Admin);

        (bool reached, Exception? error) = await SendAsync(new AdminRequest(), user, StoreWithPendingSessionOf(user, stage));

        error.ShouldBeOfType<AuthenticationFailedException>().Code.ShouldBe(AuthenticationFailedException.SecondFactorRequired);
        reached.ShouldBeFalse();
    }

    [Fact]
    public async Task Pending_session_reaches_a_request_marked_for_its_stage()
    {
        FakeCurrentUser user = FakeCurrentUser.As(Role.Employee);

        (bool reached, Exception? error) = await SendAsync(new CodeStepRequest(), user, StoreWithPendingSessionOf(user, SessionStage.PendingSecondFactor));

        error.ShouldBeNull();
        reached.ShouldBeTrue();
    }

    [Fact]
    public async Task Pending_session_is_refused_a_request_marked_for_another_stage()
    {
        // Enrolment must not be reachable with only a password when a second factor is on: it would replace it.
        FakeCurrentUser user = FakeCurrentUser.As(Role.Employee);

        (bool reached, Exception? error) = await SendAsync(new CodeStepRequest(), user, StoreWithPendingSessionOf(user, SessionStage.PendingEnrolment));

        error.ShouldBeOfType<AuthenticationFailedException>().Code.ShouldBe(AuthenticationFailedException.SecondFactorRequired);
        reached.ShouldBeFalse();
    }

    [Fact]
    public async Task Pending_session_past_its_limit_has_ended()
    {
        FakeCurrentUser user = FakeCurrentUser.As(Role.Employee);
        var store = new InMemoryIdentityStore();
        store.Sessions.Add(new Session(user.SessionId!.Value, user.TenantId!.Value, user.UserId!.Value, "hash",
            Clock.GetUtcNow() - SecondFactorPolicy.PendingLimit, SessionStage.PendingSecondFactor));

        (bool reached, Exception? error) = await SendAsync(new CodeStepRequest(), user, store);

        error.ShouldBeOfType<AuthenticationFailedException>().Code.ShouldBe(AuthenticationFailedException.SessionEnded);
        reached.ShouldBeFalse();
    }
}
