using AnewHr.Application.Common.Errors;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Common.Security;

/// <summary>
/// Default deny at runtime (docs/security.md, AuthN / AuthZ). Replaces nArchitecture's
/// <c>AuthorizationBehavior</c>, which lets the role claim "Admin" pass every request: here no role
/// is a superuser, so a right such as unmask (BR-04) is granted only where a request lists it.
/// </summary>
public sealed class SecuredRequestAuthorizationBehavior<TRequest, TResponse>(ICurrentUser currentUser)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        switch (request)
        {
            case IAnonymousRequest:
                break;
            case ISecuredRequest secured:
                if (!currentUser.IsAuthenticated || currentUser.Role is not { } role)
                {
                    throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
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

        return next(cancellationToken);
    }
}
