using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Common.Security;

/// <summary>
/// Default deny at runtime (docs/security.md, AuthN / AuthZ). Replaces nArchitecture's
/// <c>AuthorizationBehavior</c>, which lets the role claim "Admin" pass every request: here no role
/// is a superuser, so a right such as unmask (BR-04) is granted only where a request lists it.
/// A secured request also needs its session to be live: an access token outlives neither sign-out
/// nor a session ended as stolen (spec 0002, AC-7; review round 1, M-3).
/// A pending session — password proven, second step due — reaches only requests marked
/// <see cref="ISecondFactorStepRequest"/> for its stage (spec 0004, AC-1, AC-3). The stage is read
/// from the stored session, never from the access token.
/// </summary>
public sealed class SecuredRequestAuthorizationBehavior<TRequest, TResponse>(
    ICurrentUser currentUser,
    ISessionRepository sessions,
    IIntegrationCaller integrationCaller,
    TimeProvider timeProvider)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        switch (request)
        {
            case IIntegrationRequest when request is ISecuredRequest or IAnonymousRequest:
                // A request is of one kind only (the architecture test also fails the build).
                throw new AccessDeniedException();
            case IIntegrationRequest:
                // Spec 0023: decided by IntegrationRequestAuthorizationBehavior, which runs first. A key never produces a staff
                // principal, and this request is never a staff one; reaching here unverified is refused all the same.
                if (integrationCaller.KeyId is null)
                {
                    throw new AuthenticationFailedException(AuthenticationFailedException.IntegrationKeyInvalid);
                }

                break;
            case IAnonymousRequest:
                break;
            case ISecuredRequest secured:
                if (!currentUser.IsAuthenticated || currentUser.Role is not { } role)
                {
                    throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
                }

                // One primary-key lookup in the tenant-filtered sessions (A7).
                if (currentUser.SessionId is not { } sessionId
                    || await sessions.FindAsync(sessionId, cancellationToken) is not { } session
                    || !session.IsActiveAt(timeProvider.GetUtcNow()))
                {
                    throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
                }

                if (!session.IsComplete
                    && !(request is ISecondFactorStepRequest step && step.PendingStages.Contains(session.Stage)))
                {
                    throw new AuthenticationFailedException(AuthenticationFailedException.SecondFactorRequired);
                }

                if (!secured.Roles.Contains(role.ToString(), StringComparer.Ordinal))
                {
                    throw new AccessDeniedException();
                }

                break;
            default:
                // Neither secured nor anonymous: refused (the architecture test also fails the build).
                throw new AccessDeniedException();
        }

        return await next(cancellationToken);
    }
}
