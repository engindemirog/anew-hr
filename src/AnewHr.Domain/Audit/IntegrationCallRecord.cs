using AnewHr.Domain.Common;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One answered call of the integration API (spec 0023, AC-7; S6): the key, the time, the list read, the position for
/// applications and the number of items returned — no item, no business id, no key text (no string member at all).
/// Append-only, like every record.
/// </summary>
public sealed class IntegrationCallRecord : ITenantOwned
{
    /// <summary>A page holds at most 100 items.</summary>
    public const int MaxItems = 100;

    private IntegrationCallRecord()
    {
    }

    public IntegrationCallRecord(Guid id, Guid tenantId, Guid keyId, DateTimeOffset at, IntegrationList list, Guid? positionId, int items)
    {
        if ((list == IntegrationList.Applications) != positionId.HasValue)
        {
            throw new ArgumentException("A position is named for applications, and only for them.", nameof(positionId));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(items);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(items, MaxItems);
        Id = id;
        TenantId = tenantId;
        KeyId = keyId;
        At = at;
        List = list;
        PositionId = positionId;
        Items = items;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid KeyId { get; }

    public DateTimeOffset At { get; }

    public IntegrationList List { get; }

    public Guid? PositionId { get; }

    public int Items { get; }
}
