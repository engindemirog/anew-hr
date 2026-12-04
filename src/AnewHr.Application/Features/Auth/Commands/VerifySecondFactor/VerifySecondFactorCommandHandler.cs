using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Auth.Commands.VerifySecondFactor;

public sealed class VerifySecondFactorCommandHandler(
    ICurrentUser currentUser,
    ISessionRepository sessions,
    IUserRepository users,
    ISecondFactorRepository secondFactors,
    ISignInThrottleRepository throttles,
    ITotp totp,
    ISecretProtector secretProtector,
    IRecoveryCodeFactory recoveryCodes,
    ISessionTokenFactory sessionTokens,
    IAccessTokenIssuer accessTokens,
    TimeProvider timeProvider)
    : IRequestHandler<VerifySecondFactorCommand, SessionStartedResponse>
{
    public async Task<SessionStartedResponse> Handle(VerifySecondFactorCommand request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();

        // The pipeline let only a live session pending its code through; it is read again here for its id.
        Session session = await sessions.FindAsync(currentUser.SessionId!.Value, cancellationToken) is { Stage: SessionStage.PendingSecondFactor } pending
            ? pending
            : throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        User user = await users.FindAsync(session.UserId, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        if (!user.CanSignIn)
        {
            // Deactivated while this sign-in waited for its code (spec 0005, review round 1, H-1).
            await sessions.EndAllForUserAsync(user.Id, now, cancellationToken);
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        }
        SecondFactor factor = await secondFactors.FindAsync(user.Id, cancellationToken) is { IsEnabled: true } enabled
            ? enabled
            : throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);

        // Wrong codes count on the same series as wrong passwords (AC-6), reserved atomically before
        // the code is checked, so parallel guesses cannot slip past the limit (spec 0002, H-1).
        int attempt = await throttles.ReserveAttemptAsync(user.NormalizedEmail, now, cancellationToken);
        if (attempt > SignInThrottle.FailureLimit)
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.Locked);
        }

        if (!await AcceptedAsync(request, user, factor, now, cancellationToken))
        {
            if (attempt >= SignInThrottle.FailureLimit)
            {
                await throttles.LockAsync(user.NormalizedEmail, now, cancellationToken);
            }

            throw new AuthenticationFailedException(AuthenticationFailedException.InvalidCode);
        }

        await throttles.ResetAsync(user.NormalizedEmail, cancellationToken);
        SessionToken sessionToken = sessionTokens.Create();
        if (!await secondFactors.TryCompleteSessionAsync(session.Id, sessionToken.Hash, now, cancellationToken))
        {
            // A parallel code step completed it first, or it ran out: only one device gets the cookie.
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        }

        return new SessionStartedResponse(accessTokens.Issue(user, session.Id), sessionToken.Token);
    }

    private async Task<bool> AcceptedAsync(VerifySecondFactorCommand request, User user, SecondFactor factor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.RecoveryCode))
        {
            return await secondFactors.TryUseRecoveryCodeAsync(user.Id, recoveryCodes.HashOf(user.Id, request.RecoveryCode), now, cancellationToken);
        }

        byte[] secret = secretProtector.Unprotect(factor.ProtectedSecret, user.Id);
        return totp.MatchStep(secret, request.Code ?? string.Empty, now) is { } step
            && await secondFactors.TryAcceptStepAsync(user.Id, step, cancellationToken); // once only (AC-4)
    }
}
