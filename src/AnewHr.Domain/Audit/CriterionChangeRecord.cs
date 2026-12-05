using AnewHr.Domain.Common;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to a position's criteria: who made it, when, to which position and criterion, what kind,
/// and the type and place before and after (spec 0009, Requirement 9; S6). Like
/// <see cref="PositionChangeRecord"/> it only grows: this type cannot change once made, the repository
/// only appends, and the database refuses UPDATE, DELETE and TRUNCATE on its table. It holds no free
/// text, so neither a criterion's text nor its note can enter it.
/// </summary>
public sealed class CriterionChangeRecord : ITenantOwned
{
    private CriterionChangeRecord()
    {
    }

    public CriterionChangeRecord(Guid id, Guid tenantId, Guid actorUserId, Guid positionId, CriterionChange change, DateTimeOffset at)
    {
        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        PositionId = positionId;
        CriterionId = change.CriterionId;
        Kind = change.Kind;
        TypeBefore = change.TypeBefore;
        TypeAfter = change.TypeAfter;
        PlaceBefore = change.PlaceBefore;
        PlaceAfter = change.PlaceAfter;
        At = at;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public Guid PositionId { get; }

    public Guid CriterionId { get; }

    public CriterionChangeKind Kind { get; }

    /// <summary>None for <see cref="CriterionChangeKind.Added"/>.</summary>
    public CriterionType? TypeBefore { get; }

    /// <summary>None for <see cref="CriterionChangeKind.Removed"/>.</summary>
    public CriterionType? TypeAfter { get; }

    public int? PlaceBefore { get; }

    public int? PlaceAfter { get; }

    public DateTimeOffset At { get; }
}
