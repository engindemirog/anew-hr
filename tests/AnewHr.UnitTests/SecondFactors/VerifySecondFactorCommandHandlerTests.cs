using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Auth;
using AnewHr.Application.Features.Auth.Commands.VerifySecondFactor;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>Spec 0004, AC-3 to AC-6: the code step completes a pending session once, and wrong codes lock.</summary>
public sealed class VerifySecondFactorCommandHandlerTests
{
    private readonly SecondFactorTestBed _bed = new();

    public VerifySecondFactorCommandHandlerTests() => _bed.SwitchOn("0A1B2-C3D4E", "5F6G7-H8J9K");

    private Task<SessionStartedResponse> Verify(FakeCurrentUser user, string? code = null, string? recoveryCode = null) =>
        new VerifySecondFactorCommandHandler(
                user, _bed.Store, _bed.Store, _bed.Store, _bed.Store, _bed.Totp, _bed.Protector, _bed.RecoveryCodes,
                _bed.SessionTokens, new FakeAccessTokenIssuer(_bed.Time), _bed.Time)
            .Handle(new VerifySecondFactorCommand(code, recoveryCode), TestContext.Current.CancellationToken);

    private async Task<string> FailureCode(FakeCurrentUser user, string? code = null, string? recoveryCode = null) =>
        (await Should.ThrowAsync<AuthenticationFailedException>(() => Verify(user, code, recoveryCode))).Code;

    [Fact]
    public async Task Current_code_completes_the_session_and_hands_out_its_token()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingSecondFactor);

        SessionStartedResponse started = await Verify(user, _bed.CurrentCode);

        started.Stage.ShouldBe(SessionStage.Complete);
        started.SessionToken.ShouldNotBeNullOrEmpty();
        Session session = _bed.SessionOf(user);
        session.IsComplete.ShouldBeTrue();
        session.CurrentTokenHash.ShouldBe(_bed.SessionTokens.HashOf(started.SessionToken!));
    }

    [Fact]
    public async Task A_user_deactivated_while_the_code_was_due_is_refused_and_the_session_ends()
    {
        // Spec 0005, review round 1, H-1: a race with the deactivation can leave this pending session alive.
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingSecondFactor);
        _bed.User.Deactivate();

        (await FailureCode(user, _bed.CurrentCode)).ShouldBe(AuthenticationFailedException.SessionEnded);
        _bed.SessionOf(user).EndedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Accepted_code_is_refused_when_used_again()
    {
        string code = _bed.CurrentCode;
        await Verify(_bed.StartSession(SessionStage.PendingSecondFactor), code);

        (await FailureCode(_bed.StartSession(SessionStage.PendingSecondFactor), code)).ShouldBe(AuthenticationFailedException.InvalidCode);
    }

    [Fact]
    public async Task Code_of_an_earlier_step_than_the_last_accepted_is_refused()
    {
        string previous = Rfc6238TotpCodeAt(-1);
        await Verify(_bed.StartSession(SessionStage.PendingSecondFactor), _bed.CurrentCode);

        (await FailureCode(_bed.StartSession(SessionStage.PendingSecondFactor), previous)).ShouldBe(AuthenticationFailedException.InvalidCode);
    }

    [Fact]
    public async Task Recovery_code_signs_in_once_and_the_count_drops()
    {
        await Verify(_bed.StartSession(SessionStage.PendingSecondFactor), recoveryCode: "0a1b2 c3d4e");

        _bed.Store.RecoveryCodes.Count(c => c.UsedAt is null).ShouldBe(1);
        (await FailureCode(_bed.StartSession(SessionStage.PendingSecondFactor), recoveryCode: "0A1B2-C3D4E"))
            .ShouldBe(AuthenticationFailedException.InvalidCode);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_login_even_for_the_right_code()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingSecondFactor);
        for (int i = 0; i < 5; i++)
        {
            (await FailureCode(user, "000000")).ShouldBe(AuthenticationFailedException.InvalidCode);
        }

        (await FailureCode(user, _bed.CurrentCode)).ShouldBe(AuthenticationFailedException.Locked);
        _bed.SessionOf(user).IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task Correct_code_ends_the_failure_series()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingSecondFactor);
        await FailureCode(user, "000000");

        await Verify(user, _bed.CurrentCode);

        _bed.Store.Throttles.ShouldHaveSingleItem().ConsecutiveFailures.ShouldBe(0);
    }

    [Fact]
    public async Task Pending_session_completes_only_once()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingSecondFactor);
        await Verify(user, Rfc6238TotpCodeAt(-1));

        (await FailureCode(user, _bed.CurrentCode)).ShouldBe(AuthenticationFailedException.SessionEnded);
    }

    private string Rfc6238TotpCodeAt(int offset) =>
        Infrastructure.Security.Rfc6238Totp.CodeAt(_bed.Secret, Infrastructure.Security.Rfc6238Totp.StepAt(_bed.Time.GetUtcNow()) + offset);
}
