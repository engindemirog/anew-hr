using AnewHr.Domain.Common;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to an integration key: who, when, which key and what (spec 0023, AC-2; S6). Append-only: no way to
/// change once made, the port only appends, and the database refuses UPDATE, DELETE and TRUNCATE on its table. It holds
/// no string, so no key text can enter it.
/// </summary>
public sealed class IntegrationKeyChangeRecord : ITenantOwned
{
    private IntegrationKeyChangeRecord()
    {
    }

    public IntegrationKeyChangeRecord(Guid id, Guid tenantId, Guid actorUserId, Guid keyId, IntegrationKeyChangeKind kind, DateTimeOffset at)
    {
        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        KeyId = keyId;
        Kind = kind;
        At = at;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public Guid KeyId { get; }

    public IntegrationKeyChangeKind Kind { get; }

    public DateTimeOffset At { get; }
}
