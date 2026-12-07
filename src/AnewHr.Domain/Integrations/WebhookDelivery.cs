using AnewHr.Domain.Common;

namespace AnewHr.Domain.Integrations;

/// <summary>A delivery's status (spec 0024, Clarify, Delivery log).</summary>
public enum WebhookDeliveryStatus
{
    Pending,
    Delivered,
    Failed,
    Cancelled,
}

/// <summary>
/// One event for one endpoint: the delivery queue's row (spec 0024, Clarify, Delivery). It is the queue, not a record:
/// its status, attempts, next attempt and lease change as it is worked (the claims and finishes of
/// <c>IWebhookDeliveryDirectory</c>, each a single conditional statement); every attempt is recorded separately and
/// append-only. A claimed delivery is held by a lease (2 minutes) and a token; a finish counts only while the token holds.
/// </summary>
public sealed class WebhookDelivery : ITenantOwned
{
    private WebhookDelivery()
    {
    }

    public WebhookDelivery(Guid id, Guid tenantId, Guid eventId, Guid endpointId, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        EventId = eventId;
        EndpointId = endpointId;
        Status = WebhookDeliveryStatus.Pending;
        CreatedAt = createdAt;
        NextAttemptAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid EventId { get; private set; }

    public Guid EndpointId { get; private set; }

    public WebhookDeliveryStatus Status { get; private set; }

    /// <summary>Attempts made, 0–6.</summary>
    public int Attempts { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When a pending delivery is due next.</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>A claim holds the delivery until then; none when nobody holds it.</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    public Guid? LeaseToken { get; private set; }

    public WebhookOutcome? LastOutcome { get; private set; }

    public int? LastStatusCode { get; private set; }

    public DateTimeOffset? LastAttemptAt { get; private set; }

    public override string ToString() => $"{nameof(WebhookDelivery)} {{ Id = {Id}, Status = {Status} }}";
}
