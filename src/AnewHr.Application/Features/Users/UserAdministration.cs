using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;

namespace AnewHr.Application.Features.Users;

/// <summary>What every user-management change shares: the target in the actor's own organization, and its record (S6).</summary>
public sealed class UserAdministration(ICurrentUser currentUser, IUserRepository users, IUserChangeLog changeLog)
{
    public Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    public Guid TenantId => currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>The user in the actor's organization (tenant filter, A7); any other id is not found (AC-9).</summary>
    public async Task<User> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        await users.FindAsync(userId, cancellationToken) ?? throw new NotFoundException();

    /// <summary>Refuses an Administrator's change to themselves (Requirement 7).</summary>
    public void RefuseSelf(Guid userId)
    {
        if (userId == ActorId)
        {
            throw new ConflictException(ConflictException.SelfChange);
        }
    }

    /// <summary>
    /// Inside the organization lock: the actor must still be an active Administrator, since another
    /// Administrator may have demoted or deactivated them a moment ago (AC-8).
    /// </summary>
    public async Task RequireActorStillAdministratorAsync(CancellationToken cancellationToken)
    {
        if (await users.FindAsync(ActorId, cancellationToken) is not { IsActiveAdministrator: true })
        {
            throw new AccessDeniedException();
        }
    }

    public void Record(User user, UserChangeKind kind, DateTimeOffset at, Role? oldRole = null, Role? newRole = null) =>
        changeLog.Append(new UserChangeRecord(Guid.CreateVersion7(at), user.TenantId, ActorId, user.Id, kind, at, oldRole, newRole));
}
