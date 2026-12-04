using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Commands.DeactivateUser;

/// <summary>
/// Deactivates a user: every session ends at once and their setup links stop working (spec 0005,
/// Requirement 6, AC-7). Never the last active Administrator (AC-8).
/// </summary>
public sealed record DeactivateUserCommand(Guid UserId) : IRequest<DeactivateUserResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record DeactivateUserResponse;

public sealed class DeactivateUserCommandHandler(
    UserAdministration administration,
    IAdministratorGuard guard,
    ISessionRepository sessions,
    ISetupLinkRepository setupLinks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<DeactivateUserCommand, DeactivateUserResponse>
{
    public Task<DeactivateUserResponse> Handle(DeactivateUserCommand request, CancellationToken cancellationToken)
    {
        administration.RefuseSelf(request.UserId);
        return unitOfWork.InTransactionAsync(async ct =>
        {
            // Held until commit: a parallel change that could remove an Administrator waits here, then reads
            // the user and counts the Administrators afresh (AC-8).
            await guard.LockOrganizationAsync(administration.TenantId, ct);
            User user = await administration.FindAsync(request.UserId, ct);
            if (user.Status == UserStatus.Deactivated)
            {
                throw new ConflictException(ConflictException.Deactivated);
            }

            if (user.IsActiveAdministrator && !await guard.HasAnotherActiveAdministratorAsync(user.Id, ct))
            {
                throw new ConflictException(ConflictException.LastAdministrator);
            }

            await administration.RequireActorStillAdministratorAsync(ct);
            DateTimeOffset now = timeProvider.GetUtcNow();

            // One lock order on every path: organization, then the user's link rows, then the user row.
            // Setting a password through a link holds its link and then updates the user, so the links
            // are taken before the user here, or the two deadlock (review round 2, M-1).
            await setupLinks.ReplaceUnusedAsync(user.Id, now, ct);
            await guard.LockUserAsync(user.Id, ct); // before the sessions end: a sign-in in flight serializes here (H-1)
            user.Deactivate();
            await sessions.EndAllForUserAsync(user.Id, now, ct);
            administration.Record(user, UserChangeKind.Deactivated, now);
            await unitOfWork.SaveChangesAsync(ct);
            return new DeactivateUserResponse();
        }, cancellationToken);
    }
}
