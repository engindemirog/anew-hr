using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Auth.Commands.SignOut;

/// <summary>Ends the session of this device only (spec 0002, Requirement 4); also a pending one (spec 0004, Requirement 1).</summary>
public sealed record SignOutCommand : IRequest<SignOutResponse>, ISecuredRequest, ISecondFactorStepRequest
{
    public string[] Roles => Common.Security.Roles.AnySignedIn;

    public SessionStage[] PendingStages => [SessionStage.PendingSecondFactor, SessionStage.PendingEnrolment];
}

public sealed record SignOutResponse;

public sealed class SignOutCommandHandler(
    ICurrentUser currentUser,
    ISessionRepository sessions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<SignOutCommand, SignOutResponse>
{
    public async Task<SignOutResponse> Handle(SignOutCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.SessionId is { } sessionId
            && await sessions.FindAsync(sessionId, cancellationToken) is Session session)
        {
            session.End(timeProvider.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new SignOutResponse();
    }
}
