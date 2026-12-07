using AnewHr.Domain.Common;
using AnewHr.Domain.Integrations;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One delivery attempt (spec 0024, AC-7; S6): which delivery of which endpoint, when it started, how it ended, the
/// answer's status code when there was one, and how long it took. Append-only, like every record; no string member, so
/// no address, body, signature or answer can enter it. The endpoint's attempts of the last 60 s are its minute budget.
/// </summary>
public sealed class WebhookAttemptRecord : ITenantOwned
{
    private WebhookAttemptRecord()
    {
    }

    public WebhookAttemptRecord(Guid id, Guid tenantId, Guid deliveryId, Guid endpointId, DateTimeOffset at, WebhookOutcome outcome, int? statusCode, int durationMs)
    {
        Id = id;
        TenantId = tenantId;
        DeliveryId = deliveryId;
        EndpointId = endpointId;
        At = at;
        Outcome = outcome;
        StatusCode = statusCode;
        DurationMs = durationMs;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid DeliveryId { get; }

    public Guid EndpointId { get; }

    public DateTimeOffset At { get; }

    public WebhookOutcome Outcome { get; }

    public int? StatusCode { get; }

    public int DurationMs { get; }
}
