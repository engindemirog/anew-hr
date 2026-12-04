using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Auth;
using AnewHr.Application.Features.Auth.Commands.SignIn;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.Auth;

/// <summary>
/// Spec 0002, AC-4 and AC-5 (lock after 5 failures for 15 minutes, per e-mail); spec 0004, AC-1 and
/// AC-3 (a second step after the password). The lock rules do not depend on the role, so the main
/// login is an Employee without a second factor, whose correct password still starts a session.
/// </summary>
public sealed class SignInCommandHandlerTests
{
    private const string Password = "correct horse battery";
    private readonly InMemoryIdentityStore _store = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly User _user;

    public SignInCommandHandlerTests()
    {
        _user = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada Lovelace", "ada@acme.test", _hasher.Hash(Password), Role.Employee, _time.GetUtcNow());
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

    private User AddUser(Role role, string email)
    {
        var user = new User(Guid.NewGuid(), _user.TenantId, "Grace Hopper", email, _hasher.Hash(Password), role, _time.GetUtcNow());
        _store.Users.Add(user);
        return user;
    }

    private void SwitchSecondFactorOn(User user)
    {
        var factor = new SecondFactor(user.Id, user.TenantId, "k1.protected", _time.GetUtcNow());
        factor.TryEnable(1, _time.GetUtcNow());
        _store.SecondFactors.Add(factor);
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.HrManager)]
    public async Task Mandatory_role_without_second_factor_gets_only_a_pending_enrolment(Role role)
    {
        User user = AddUser(role, "grace@acme.test");

        SessionStartedResponse started = await SignIn("grace@acme.test", Password);

        started.Stage.ShouldBe(SessionStage.PendingEnrolment);
        started.SessionToken.ShouldBeNull(); // no cookie: a password alone never yields a continuable session
        Session session = _store.Sessions.ShouldHaveSingleItem();
        session.UserId.ShouldBe(user.Id);
        session.Stage.ShouldBe(SessionStage.PendingEnrolment);
        session.PendingUntil.ShouldBe(_time.GetUtcNow() + SecondFactorPolicy.PendingLimit);
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.Employee)]
    public async Task Second_factor_on_gives_a_pending_session_waiting_for_the_code(Role role)
    {
        SwitchSecondFactorOn(AddUser(role, "grace@acme.test"));

        SessionStartedResponse started = await SignIn("grace@acme.test", Password);

        started.Stage.ShouldBe(SessionStage.PendingSecondFactor);
        started.SessionToken.ShouldBeNull();
        _store.Sessions.ShouldHaveSingleItem().Stage.ShouldBe(SessionStage.PendingSecondFactor);
    }

    [Fact]
    public async Task Other_role_without_second_factor_is_signed_in_by_the_password()
    {
        SessionStartedResponse started = await SignIn("ada@acme.test", Password);

        started.Stage.ShouldBe(SessionStage.Complete);
        _store.Sessions.ShouldHaveSingleItem().IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task Correct_password_with_a_code_due_neither_fails_nor_ends_the_failure_series()
    {
        // AC-6: signing in again must not wipe out wrong codes; the series ends only when the code is proven.
        SwitchSecondFactorOn(AddUser(Role.Employee, "grace@acme.test"));
        await FailTimes("grace@acme.test", 4);

        (await SignIn("grace@acme.test", Password)).Stage.ShouldBe(SessionStage.PendingSecondFactor);
        (await SignIn("grace@acme.test", Password)).Stage.ShouldBe(SessionStage.PendingSecondFactor);

        _store.Throttles.ShouldHaveSingleItem().ConsecutiveFailures.ShouldBe(4);
    }

    [Fact]
    public async Task Invited_user_gets_the_wrong_password_answer_and_the_same_work()
    {
        // Spec 0005, AC-5: no password yet, so sign-in is refused exactly like an unknown e-mail.
        _store.Users.Add(User.Invite(Guid.NewGuid(), _user.TenantId, "Ines Invited", "ines@acme.test", Role.Employee, _time.GetUtcNow()));

        (await FailureCode("ines@acme.test", Password)).ShouldBe(AuthenticationFailedException.InvalidCredentials);

        _hasher.NothingVerifications.ShouldBe(1);
        _store.Throttles.ShouldHaveSingleItem().ConsecutiveFailures.ShouldBe(1);
        _store.Sessions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Deactivated_user_with_the_correct_password_gets_the_wrong_password_answer_and_counts_toward_the_lock()
    {
        // Spec 0005, AC-5.
        _user.Deactivate();

        await FailTimes("ada@acme.test", 5);

        (await FailureCode("ada@acme.test", Password)).ShouldBe(AuthenticationFailedException.Locked);
        _hasher.NothingVerifications.ShouldBe(5);
        _store.Sessions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Deactivated_user_with_the_correct_password_is_refused()
    {
        _user.Deactivate();

        (await FailureCode("ada@acme.test", Password)).ShouldBe(AuthenticationFailedException.InvalidCredentials);
        _store.Sessions.ShouldBeEmpty();
    }
}
