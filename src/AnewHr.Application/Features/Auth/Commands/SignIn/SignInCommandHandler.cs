using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Auth.Commands.SignIn;

public sealed class SignInCommandHandler(
    ISignInDirectory directory,
    ISignInThrottleRepository throttles,
    ISessionRepository sessions,
    IPasswordHasher passwordHasher,
    ISessionTokenFactory sessionTokens,
    IAccessTokenIssuer accessTokens,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<SignInCommand, SessionStartedResponse>
{
    public async Task<SessionStartedResponse> Handle(SignInCommand request, CancellationToken cancellationToken)
    {
        string email = User.Normalize(request.Email);
        DateTimeOffset now = timeProvider.GetUtcNow();

        // Counted per e-mail whether or not it belongs to a login: the lock reveals nothing (Requirement 3).
        // The attempt is reserved atomically before the password check, so parallel attempts cannot
        // slip past the limit (review round 1, H-1).
        int attempt = await throttles.ReserveAttemptAsync(email, now, cancellationToken);
        if (attempt > SignInThrottle.FailureLimit)
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.Locked);
        }

        User? user = await directory.FindUserByEmailAsync(email, cancellationToken);
        bool passwordMatches;
        if (user is not { CanSignIn: true, PasswordHash: { } passwordHash })
        {
            // An unknown e-mail, an invited user without a password, or a deactivated user (spec 0005,
            // AC-5): the same work and the same answer as a wrong password, so nobody learns which.
            passwordHasher.VerifyAgainstNothing(request.Password);
            passwordMatches = false;
        }
        else
        {
            passwordMatches = passwordHasher.Verify(passwordHash, request.Password);
        }

        if (!passwordMatches || user is null)
        {
            if (attempt >= SignInThrottle.FailureLimit)
            {
                await throttles.LockAsync(email, now, cancellationToken);
            }

            throw new AuthenticationFailedException(AuthenticationFailedException.InvalidCredentials);
        }

        // The session is stored in one transaction with a fresh read of the user under a shared row lock:
        // a deactivation or role change that committed during the password check is seen here, and one
        // that comes now waits until this session exists, then ends it (spec 0005, review round 1, H-1).
        SessionStartedResponse? started = await unitOfWork.InTransactionAsync(
            ct => StartSessionAsync(user.Id, email, now, ct), cancellationToken);
        if (started is null)
        {
            if (attempt >= SignInThrottle.FailureLimit)
            {
                await throttles.LockAsync(email, now, cancellationToken);
            }

            throw new AuthenticationFailedException(AuthenticationFailedException.InvalidCredentials);
        }

        return started;
    }

    private async Task<SessionStartedResponse?> StartSessionAsync(Guid userId, string email, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await directory.ReadUserForSessionAsync(userId, cancellationToken) is not { CanSignIn: true } user)
        {
            return null; // deactivated meanwhile: the wrong-password answer, as at the password check (AC-5)
        }

        SessionStage stage = await directory.HasEnabledSecondFactorAsync(user.Id, cancellationToken)
            ? SessionStage.PendingSecondFactor
            : SecondFactorPolicy.IsMandatoryFor(user.Role) ? SessionStage.PendingEnrolment : SessionStage.Complete;
        SessionToken sessionToken = sessionTokens.Create();
        var session = new Session(Guid.CreateVersion7(now), user.TenantId, user.Id, sessionToken.Hash, now, stage);
        sessions.Add(session);

        if (stage != SessionStage.Complete)
        {
            // Spec 0004: the second step is still due. The password was no failure, but the series of
            // failures goes on until that step succeeds, so signing in again never wipes out wrong codes
            // (AC-6). The pending session's token is never handed out: no cookie before the second step.
            await throttles.ForgiveAttemptAsync(email, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new SessionStartedResponse(accessTokens.Issue(user, session.Id), null, stage);
        }

        await throttles.ResetAsync(email, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new SessionStartedResponse(accessTokens.Issue(user, session.Id), sessionToken.Token);
    }
}
