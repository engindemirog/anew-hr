using AnewHr.Domain.Common;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to a webhook endpoint: who, when, which endpoint and what (spec 0024, AC-7; S6). Append-only: no way to
/// change once made, the port only appends, and the database refuses UPDATE, DELETE and TRUNCATE on its table. It holds
/// no string, so no address or secret can enter it.
/// </summary>
public sealed class WebhookEndpointChangeRecord : ITenantOwned
{
    private WebhookEndpointChangeRecord()
    {
    }

    public WebhookEndpointChangeRecord(Guid id, Guid tenantId, Guid actorUserId, Guid endpointId, WebhookEndpointChangeKind kind, DateTimeOffset at)
    {
        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        EndpointId = endpointId;
        Kind = kind;
        At = at;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public Guid EndpointId { get; }

    public WebhookEndpointChangeKind Kind { get; }

    public DateTimeOffset At { get; }
}
