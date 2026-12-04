using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Commands.ChangeRole;

/// <summary>
/// Changes an Active or Invited user's role and ends every session of theirs, so their next sign-in
/// carries the new role (spec 0005, Requirement 5, AC-6). Never the last active Administrator (AC-8).
/// </summary>
public sealed record ChangeRoleCommand(Guid UserId, Role Role) : IRequest<ChangeRoleResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record ChangeRoleResponse;

public sealed class ChangeRoleCommandValidator : AbstractValidator<ChangeRoleCommand>
{
    public ChangeRoleCommandValidator() => RuleFor(c => c.Role).IsInEnum().WithMessage("validation.required");
}

public sealed class ChangeRoleCommandHandler(
    UserAdministration administration,
    IAdministratorGuard guard,
    ISessionRepository sessions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ChangeRoleCommand, ChangeRoleResponse>
{
    public Task<ChangeRoleResponse> Handle(ChangeRoleCommand request, CancellationToken cancellationToken)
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

            if (user.Role == request.Role)
            {
                return new ChangeRoleResponse(); // nothing changes, nothing ends, nothing is recorded
            }

            if (user.IsActiveAdministrator && !await guard.HasAnotherActiveAdministratorAsync(user.Id, ct))
            {
                throw new ConflictException(ConflictException.LastAdministrator);
            }

            await administration.RequireActorStillAdministratorAsync(ct);
            await guard.LockUserAsync(user.Id, ct); // before the sessions end: a sign-in in flight serializes here (H-1)
            DateTimeOffset now = timeProvider.GetUtcNow();
            Role oldRole = user.Role;
            user.ChangeRole(request.Role);
            await sessions.EndAllForUserAsync(user.Id, now, ct);
            administration.Record(user, UserChangeKind.RoleChanged, now, oldRole, request.Role);
            await unitOfWork.SaveChangesAsync(ct);
            return new ChangeRoleResponse();
        }, cancellationToken);
    }
}
