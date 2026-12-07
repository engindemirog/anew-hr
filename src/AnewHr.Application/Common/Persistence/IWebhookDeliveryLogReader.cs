using AnewHr.Domain.Integrations;

namespace AnewHr.Application.Common.Persistence;

/// <summary>One delivery as the log shows it (spec 0024, AC-7): ids, enums, times and counts — never a payload field.</summary>
public sealed record WebhookDeliveryRow(
    Guid Id,
    Guid EventId,
    WebhookEventType EventType,
    DateTimeOffset OccurredAt,
    WebhookDeliveryStatus Status,
    int Attempts,
    WebhookOutcome? LastOutcome,
    int? LastStatusCode,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? NextAttemptAt);

/// <summary>An endpoint's deliveries, newest first, of the current organization only (tenant filter, A7).</summary>
public interface IWebhookDeliveryLogReader
{
    public const int Shown = 100;

    Task<IReadOnlyList<WebhookDeliveryRow>> NewestAsync(Guid endpointId, int count, CancellationToken cancellationToken);
}
