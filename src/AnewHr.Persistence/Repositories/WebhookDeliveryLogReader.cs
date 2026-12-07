using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Integrations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>Spec 0024, AC-7: an endpoint's newest deliveries with their event's type and time — never a payload column.</summary>
internal sealed class WebhookDeliveryLogReader(AnewHrDbContext context) : IWebhookDeliveryLogReader
{
    public async Task<IReadOnlyList<WebhookDeliveryRow>> NewestAsync(Guid endpointId, int count, CancellationToken cancellationToken) =>
        await (from delivery in context.WebhookDeliveries.AsNoTracking()
               join webhookEvent in context.WebhookEvents.AsNoTracking() on delivery.EventId equals webhookEvent.Id
               where delivery.EndpointId == endpointId
               orderby delivery.CreatedAt descending, delivery.Id descending
               select new WebhookDeliveryRow(
                   delivery.Id,
                   webhookEvent.Id,
                   webhookEvent.Type,
                   webhookEvent.OccurredAt,
                   delivery.Status,
                   delivery.Attempts,
                   delivery.LastOutcome,
                   delivery.LastStatusCode,
                   delivery.LastAttemptAt,
                   delivery.Status == WebhookDeliveryStatus.Pending ? delivery.NextAttemptAt : null))
            .Take(count)
            .ToListAsync(cancellationToken);
}
