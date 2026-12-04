using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Auth;
using AnewHr.Application.Features.Auth.Commands.SignIn;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.Auth;

/// <summary>Spec 0002, AC-4 and AC-5 (lock after 5 failures for 15 minutes, per e-mail).</summary>
public sealed class SignInCommandHandlerTests
{
    private const string Password = "correct horse battery";
    private readonly InMemoryIdentityStore _store = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly User _user;

    public SignInCommandHandlerTests()
    {
        _user = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada Admin", "ada@acme.test", _hasher.Hash(Password), Role.Admin, _time.GetUtcNow());
        _store.Users.Add(_user);
    }

    private SignInCommandHandler Handler() =>
        new(_store, _store, _store, _hasher, new FakeSessionTokenFactory(), new FakeAccessTokenIssuer(_time), _store, _time);

    private Task<SessionStartedResponse> SignIn(string email, string password) =>
        Handler().Handle(new SignInCommand(email, password), TestContext.Current.CancellationToken);

    private async Task<string> FailureCode(string email, string password) =>
        (await Should.ThrowAsync<AuthenticationFailedException>(() => SignIn(email, password))).Code;

    private async Task FailTimes(string email, int times)
    {
        for (int i = 0; i < times; i++)
        {
            (await FailureCode(email, "wrong password!")).ShouldBe(AuthenticationFailedException.InvalidCredentials);
        }
    }

    [Fact]
    public async Task Correct_password_starts_a_session()
    {
        SessionStartedResponse started = await SignIn("  ADA@acme.TEST ", Password);

        started.SessionToken.ShouldNotBeNullOrEmpty();
        Session session = _store.Sessions.ShouldHaveSingleItem();
        session.UserId.ShouldBe(_user.Id);
        session.TenantId.ShouldBe(_user.TenantId);
        session.CurrentTokenHash.ShouldNotBe(started.SessionToken);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_fail_with_the_same_code_and_the_same_work()
    {
        (await FailureCode("ada@acme.test", "wrong password!")).ShouldBe(AuthenticationFailedException.InvalidCredentials);
        (await FailureCode("nobody@acme.test", "wrong password!")).ShouldBe(AuthenticationFailedException.InvalidCredentials);
        _hasher.NothingVerifications.ShouldBe(1);
    }

    [Fact]
    public async Task Five_failures_lock_the_login_even_for_the_correct_password()
    {
        await FailTimes("ada@acme.test", 5);

        (await FailureCode("ada@acme.test", Password)).ShouldBe(AuthenticationFailedException.Locked);
        _store.Sessions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Lock_holds_at_14_59_and_ends_at_15_00()
    {
        await FailTimes("ada@acme.test", 5);

        _time.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(59));
        (await FailureCode("ada@acme.test", Password)).ShouldBe(AuthenticationFailedException.Locked);

        _time.Advance(TimeSpan.FromSeconds(1));
        (await SignIn("ada@acme.test", Password)).SessionToken.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Four_failures_then_a_success_reset_the_count()
    {
        await FailTimes("ada@acme.test", 4);
        await SignIn("ada@acme.test", Password);

        await FailTimes("ada@acme.test", 4);
        (await SignIn("ada@acme.test", Password)).SessionToken.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Unknown_email_gets_the_same_lock_after_five_failures()
    {
        await FailTimes("nobody@acme.test", 5);

        (await FailureCode("nobody@acme.test", Password)).ShouldBe(AuthenticationFailedException.Locked);
    }

    [Fact]
    public async Task Lock_counts_by_email_ignoring_case_and_spaces()
    {
        await FailTimes("ADA@acme.test", 3);
        await FailTimes(" ada@ACME.test ", 2);

        (await FailureCode("ada@acme.test", Password)).ShouldBe(AuthenticationFailedException.Locked);
    }
}
