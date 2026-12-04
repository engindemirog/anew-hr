using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.SecondFactors.Commands.ConfirmEnrolment;
using AnewHr.Application.Features.SecondFactors.Commands.StartEnrolment;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>Spec 0004, AC-1, AC-2 and AC-7: enrolment completes only with a current code and yields 10 distinct recovery codes once.</summary>
public sealed class ConfirmEnrolmentCommandHandlerTests
{
    private readonly SecondFactorTestBed _bed = new(Role.Admin);

    private Task<StartEnrolmentResponse> Start(FakeCurrentUser user) =>
        new StartEnrolmentCommandHandler(user, _bed.Store, _bed.Store, _bed.Totp, _bed.Protector, new QrCodeSvg(), _bed.Store, _bed.Time)
            .Handle(new StartEnrolmentCommand(), TestContext.Current.CancellationToken);

    private Task<ConfirmEnrolmentResponse> Confirm(FakeCurrentUser user, string code) =>
        new ConfirmEnrolmentCommandHandler(
                user, _bed.Store, _bed.Store, _bed.Store, _bed.Store, _bed.Totp, _bed.Protector, _bed.RecoveryCodes,
                _bed.SessionTokens, new FakeAccessTokenIssuer(_bed.Time), _bed.Store, _bed.Time)
            .Handle(new ConfirmEnrolmentCommand(code), TestContext.Current.CancellationToken);

    private string CodeFor(StartEnrolmentResponse started) =>
        Rfc6238Totp.CodeAt(Base32Decode(started.Key), Rfc6238Totp.StepAt(_bed.Time.GetUtcNow()));

    [Fact]
    public async Task Start_shows_the_key_as_text_link_and_image_and_stores_only_ciphertext()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingEnrolment);

        StartEnrolmentResponse started = await Start(user);

        started.Key.Length.ShouldBe(32);
        started.Link.ShouldStartWith("otpauth://totp/");
        started.Link.ShouldContain("secret=" + started.Key);
        started.QrCodeSvg.ShouldStartWith("<svg");
        SecondFactor stored = _bed.Store.SecondFactors.ShouldHaveSingleItem();
        stored.IsEnabled.ShouldBeFalse();
        stored.ProtectedSecret.ShouldNotContain(started.Key);
        started.ToString().ShouldNotContain(started.Key);
    }

    [Fact]
    public async Task Wrong_code_does_not_complete_enrolment()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingEnrolment);
        await Start(user);

        (await Should.ThrowAsync<AuthenticationFailedException>(() => Confirm(user, "000000"))).Code.ShouldBe(AuthenticationFailedException.InvalidCode);

        _bed.Store.SecondFactors.ShouldHaveSingleItem().IsEnabled.ShouldBeFalse();
        _bed.SessionOf(user).Stage.ShouldBe(SessionStage.PendingEnrolment);
    }

    [Fact]
    public async Task Current_code_switches_it_on_with_ten_distinct_recovery_codes_stored_as_hashes()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingEnrolment);
        StartEnrolmentResponse started = await Start(user);

        ConfirmEnrolmentResponse confirmed = await Confirm(user, CodeFor(started));

        confirmed.RecoveryCodes.Count.ShouldBe(10);
        confirmed.RecoveryCodes.Distinct().Count().ShouldBe(10);
        _bed.Store.SecondFactors.ShouldHaveSingleItem().IsEnabled.ShouldBeTrue();
        _bed.Store.RecoveryCodes.Select(c => c.Hash).ShouldBe(confirmed.RecoveryCodes.Select(c => _bed.RecoveryCodes.HashOf(_bed.User.Id, c)), ignoreOrder: true);
        _bed.Store.RecoveryCodes.ShouldAllBe(c => !confirmed.RecoveryCodes.Contains(c.Hash));
        confirmed.ToString().ShouldNotContain(confirmed.RecoveryCodes[0]);
    }

    [Fact]
    public async Task Confirming_a_pending_enrolment_sign_in_completes_the_session()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingEnrolment);
        StartEnrolmentResponse started = await Start(user);

        ConfirmEnrolmentResponse confirmed = await Confirm(user, CodeFor(started));

        confirmed.Started.ShouldNotBeNull().SessionToken.ShouldNotBeNullOrEmpty();
        _bed.SessionOf(user).IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task A_user_deactivated_while_enrolling_is_refused_and_the_session_ends()
    {
        // Spec 0005, review round 1, H-1: a race with the deactivation can leave this pending session alive.
        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingEnrolment);
        StartEnrolmentResponse started = await Start(user);
        _bed.User.Deactivate();

        (await Should.ThrowAsync<AuthenticationFailedException>(() => Confirm(user, CodeFor(started)))).Code.ShouldBe(AuthenticationFailedException.SessionEnded);
        _bed.SessionOf(user).EndedAt.ShouldNotBeNull();
        _bed.Store.SecondFactors.ShouldAllBe(f => !f.IsEnabled);
    }

    [Fact]
    public async Task Completing_an_enrolment_sign_in_ends_the_failure_series()
    {
        // The sign-in is complete only now; the password step left the series running (Amendment A-4).
        for (int i = 0; i < 4; i++)
        {
            await _bed.Store.ReserveAttemptAsync(_bed.User.NormalizedEmail, _bed.Time.GetUtcNow(), TestContext.Current.CancellationToken);
        }

        FakeCurrentUser user = _bed.StartSession(SessionStage.PendingEnrolment);
        await Confirm(user, CodeFor(await Start(user)));

        _bed.Store.Throttles.ShouldHaveSingleItem().ConsecutiveFailures.ShouldBe(0);
    }

    [Fact]
    public async Task Enrolling_from_my_security_keeps_the_session_and_hands_out_no_new_token()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.Complete);
        StartEnrolmentResponse started = await Start(user);

        (await Confirm(user, CodeFor(started))).Started.ShouldBeNull();
    }

    [Fact]
    public async Task Second_look_never_shows_the_codes_again()
    {
        FakeCurrentUser user = _bed.StartSession(SessionStage.Complete);
        StartEnrolmentResponse started = await Start(user);
        string code = CodeFor(started);
        await Confirm(user, code);

        (await Should.ThrowAsync<ConflictException>(() => Confirm(user, code))).Code.ShouldBe(ConflictException.SecondFactorAlreadyOn);
        (await Should.ThrowAsync<ConflictException>(() => Start(user))).Code.ShouldBe(ConflictException.SecondFactorAlreadyOn);
    }

    private static byte[] Base32Decode(string key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0;
        int bits = 0;
        foreach (char c in key)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. bytes];
    }
}
