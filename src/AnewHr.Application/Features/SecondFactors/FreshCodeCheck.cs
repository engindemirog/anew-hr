using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;

namespace AnewHr.Application.Features.SecondFactors;

/// <summary>
/// A current authenticator code asked again of a signed-in person, as a step-up before a sensitive change (spec 0004,
/// switching the second factor off; spec 0023, creating an integration key). Extracted from
/// <c>DisableSecondFactorCommand</c> without a change in behaviour (plan 0023, A-8), in order:
/// <list type="number">
/// <item>one attempt is reserved on the person's sign-in throttle; past the limit the answer is <c>auth.locked</c>;</item>
/// <item>the code must match one TOTP step of the person's enabled factor, and that step is accepted once (a code used
/// for one step-up or sign-in is refused for the next);</item>
/// <item>a wrong code answers <c>auth.invalid-code</c>, and the attempt that reaches the limit locks for 15 minutes;</item>
/// <item>a right code resets the throttle.</item>
/// </list>
/// A person without an enabled factor (an Administrator always has one) gets <c>auth.invalid-code</c>, counted the same.
/// Each statement commits on its own, before the caller's change: a refused code is counted even when nothing changes.
/// </summary>
public sealed class FreshCodeCheck(
    ISignInThrottleRepository throttles,
    ISecondFactorRepository secondFactors,
    ITotp totp,
    ISecretProtector secretProtector)
{
    public async Task RequireAsync(User user, SecondFactor? factor, string code, DateTimeOffset now, CancellationToken cancellationToken)
    {
        int attempt = await throttles.ReserveAttemptAsync(user.NormalizedEmail, now, cancellationToken);
        if (attempt > SignInThrottle.FailureLimit)
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.Locked);
        }

        byte[]? secret = factor is { IsEnabled: true } ? secretProtector.Unprotect(factor.ProtectedSecret, user.Id) : null;
        if (secret is null
            || totp.MatchStep(secret, code, now) is not { } step
            || !await secondFactors.TryAcceptStepAsync(user.Id, step, cancellationToken))
        {
            if (attempt >= SignInThrottle.FailureLimit)
            {
                await throttles.LockAsync(user.NormalizedEmail, now, cancellationToken);
            }

            throw new AuthenticationFailedException(AuthenticationFailedException.InvalidCode);
        }

        await throttles.ResetAsync(user.NormalizedEmail, cancellationToken);
    }
}
