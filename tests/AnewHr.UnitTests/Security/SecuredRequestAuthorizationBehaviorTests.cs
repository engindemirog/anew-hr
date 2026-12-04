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

    private static async Task<(bool Reached, Exception? Error)> SendAsync<TRequest>(TRequest request, ICurrentUser user)
        where TRequest : IRequest<string>
    {
        bool reached = false;
        var behavior = new SecuredRequestAuthorizationBehavior<TRequest, string>(user);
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
}
