using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Auth.Commands.ContinueSession;

/// <summary>
/// Exchanges the single-use session token for a new one and a fresh access token (spec 0002,
/// Requirement 4). A token that was already exchanged ends the whole session: it was copied.
/// </summary>
public sealed record ContinueSessionCommand(string SessionToken) : IRequest<SessionStartedResponse>, IAnonymousRequest
{
    public override string ToString() => nameof(ContinueSessionCommand);
}

public sealed class ContinueSessionCommandHandler(
    ISignInDirectory directory,
    ISessionTokenFactory sessionTokens,
    IAccessTokenIssuer accessTokens,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ContinueSessionCommand, SessionStartedResponse>
{
    public async Task<SessionStartedResponse> Handle(ContinueSessionCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.SessionToken))
        {
            // No session was presented at all: nothing ended, so the web app shows no "session ended" message.
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        string presentedHash = sessionTokens.HashOf(request.SessionToken);
        Session? session = await directory.FindSessionByTokenHashAsync(presentedHash, cancellationToken);
        if (session is null || !session.IsActiveAt(now))
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        }

        if (session.CurrentTokenHash != presentedHash)
        {
            session.End(now); // a replaced token came back (AC-7)
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        }

        User user = await directory.FindUserAsync(session.UserId, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        if (!user.CanSignIn)
        {
            // Deactivated after this session began (a race with the deactivation's ending of sessions):
            // the session ends here rather than living on (spec 0005, review round 1, H-1).
            await directory.EndSessionAsync(session.Id, now, cancellationToken);
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        }

        SessionToken next = sessionTokens.Create();
        if (!await directory.RotateSessionAsync(session.Id, presentedHash, next.Hash, now, cancellationToken))
        {
            // Another exchange of the same token won the race: the token was used twice (M-1, AC-7).
            await directory.EndSessionAsync(session.Id, now, cancellationToken);
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        }

        return new SessionStartedResponse(accessTokens.Issue(user, session.Id), next.Token);
    }
}
