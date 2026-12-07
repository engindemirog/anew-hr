using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Integrations;

namespace AnewHr.Application.Features.Webhooks;

/// <summary>
/// One endpoint of the list (spec 0024, User experience; AC-1): the address without its query string, never the secret.
/// Creator and status changer are staff names; the last delivery is the newest one's time and status, none before it.
/// </summary>
public sealed record WebhookEndpointView(
    Guid Id,
    string Name,
    string Address,
    IReadOnlyList<WebhookEventType> Events,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    WebhookEndpointStatus Status,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    DateTimeOffset? LastDeliveryAt,
    WebhookDeliveryStatus? LastDeliveryStatus)
{
    public override string ToString() => $"{nameof(WebhookEndpointView)} {{ Id = {Id}, Status = {Status} }}";

    public static WebhookEndpointView Of(WebhookEndpointRow row) =>
        new(
            row.Id,
            row.Name,
            WebhookAddress.DisplayOf(row.Url),
            [.. new[] { (row.SendsApplicationCreated, WebhookEventType.ApplicationCreated), (row.SendsStageChanged, WebhookEventType.ApplicationStageChanged) }.Where(e => e.Item1).Select(e => e.Item2)],
            row.CreatedAt,
            row.CreatedByName,
            row.Status,
            row.StatusChangedAt,
            row.StatusChangedByName,
            row.LastDeliveryAt,
            row.LastDeliveryStatus);
}

/// <summary>The organization's endpoints — not deleted first, newest first; then deleted ones, newest first — and the cap.</summary>
public sealed record WebhookEndpointsView(IReadOnlyList<WebhookEndpointView> Endpoints, int MaxEndpoints)
{
    public override string ToString() => $"{nameof(WebhookEndpointsView)} {{ Endpoints = {Endpoints.Count} }}";
}

/// <summary>What a disable, enable or delete answers.</summary>
public sealed record WebhookEndpointChanged(Guid Id, WebhookEndpointStatus Status, DateTimeOffset At);

/// <summary>The endpoint a delivery log belongs to: name, address without its query string, status.</summary>
public sealed record WebhookEndpointSummary(Guid Id, string Name, string Address, WebhookEndpointStatus Status)
{
    public override string ToString() => $"{nameof(WebhookEndpointSummary)} {{ Id = {Id}, Status = {Status} }}";
}

/// <summary>
/// An endpoint's newest deliveries (spec 0024, AC-7): ids, enums, times and counts only — never a payload. Shown is how
/// many are listed here, at most 100 (VERIFY round 1, F-6).
/// </summary>
public sealed record WebhookDeliveriesView(WebhookEndpointSummary Endpoint, IReadOnlyList<WebhookDeliveryRow> Deliveries, int Shown);
