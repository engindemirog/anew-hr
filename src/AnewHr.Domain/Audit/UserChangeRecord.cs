using AnewHr.Domain.Common;
using AnewHr.Domain.Identity;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to a user: who made it, when, to whom, and what (spec 0005, Requirement 9; S6). The
/// record only grows: this type has no way to change once made, the repository only appends, and the
/// database refuses UPDATE, DELETE and TRUNCATE on its table. It holds no free text, so neither a
/// password nor a setup link can enter it.
/// </summary>
public sealed class UserChangeRecord : ITenantOwned
{
    private UserChangeRecord()
    {
    }

    public UserChangeRecord(Guid id, Guid tenantId, Guid actorUserId, Guid userId, UserChangeKind kind, DateTimeOffset at, Role? oldRole = null, Role? newRole = null)
    {
        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        UserId = userId;
        Kind = kind;
        At = at;
        OldRole = oldRole;
        NewRole = newRole;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    /// <summary>Who made the change: the Administrator, or for a password set through a link, the person themselves.</summary>
    public Guid ActorUserId { get; }

    public Guid UserId { get; }

    public UserChangeKind Kind { get; }

    public DateTimeOffset At { get; }

    public Role? OldRole { get; }

    public Role? NewRole { get; }
}
