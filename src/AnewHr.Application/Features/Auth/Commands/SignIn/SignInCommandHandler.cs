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
        SignInThrottle? throttle = await throttles.FindAsync(email, cancellationToken);
        if (throttle is not null && throttle.IsLockedAt(now))
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.Locked);
        }

        User? user = await directory.FindUserByEmailAsync(email, cancellationToken);
        bool passwordMatches;
        if (user is null)
        {
            passwordHasher.VerifyAgainstNothing(request.Password); // same work as a wrong password
            passwordMatches = false;
        }
        else
        {
            passwordMatches = passwordHasher.Verify(user.PasswordHash, request.Password);
        }

        if (!passwordMatches || user is null)
        {
            if (throttle is null)
            {
                throttle = new SignInThrottle(email);
                throttles.Add(throttle);
            }

            throttle.RecordFailure(now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new AuthenticationFailedException(AuthenticationFailedException.InvalidCredentials);
        }

        throttle?.Reset();
        SessionToken sessionToken = sessionTokens.Create();
        var session = new Session(Guid.CreateVersion7(now), user.TenantId, user.Id, sessionToken.Hash, now);
        sessions.Add(session);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SessionStartedResponse(accessTokens.Issue(user, session.Id), sessionToken.Token);
    }
}
