using AnewHr.Domain.Common;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to a position: who made it, when, to which position, what kind, and the status before
/// and after (spec 0008, Requirement 10; S6). Like <see cref="UserChangeRecord"/> it only grows: this
/// type cannot change once made, the repository only appends, and the database refuses UPDATE, DELETE
/// and TRUNCATE on its table. It holds no free text, so no posting text can enter it.
/// </summary>
public sealed class PositionChangeRecord : ITenantOwned
{
    private PositionChangeRecord()
    {
    }

    public PositionChangeRecord(Guid id, Guid tenantId, Guid actorUserId, Guid positionId, PositionChangeKind kind, DateTimeOffset at, PositionStatus? oldStatus, PositionStatus newStatus)
    {
        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        PositionId = positionId;
        Kind = kind;
        At = at;
        OldStatus = oldStatus;
        NewStatus = newStatus;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public Guid PositionId { get; }

    public PositionChangeKind Kind { get; }

    public DateTimeOffset At { get; }

    /// <summary>None for <see cref="PositionChangeKind.Created"/>: there was no status before.</summary>
    public PositionStatus? OldStatus { get; }

    public PositionStatus NewStatus { get; }
}
