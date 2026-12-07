using AnewHr.Application.Common.Integrations;
using AnewHr.Domain.Integrations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Spec 0024, AC-3 (plan A-6): adds events and their deliveries to the caller's unit of work; the caller's save commits
/// them with its action. The subscribed <i>Active</i> endpoints are read with <c>FOR SHARE</c> (the tenant written
/// explicitly, Known traps): a disable or delete waits for the action's transaction, or — committed first — has already
/// taken the endpoint out (a waiting share lock re-reads the committed row). Ids are handed out in ascending order, so
/// the event and delivery rows are inserted in the order of the drafts (Known traps, spec 0020).
/// </summary>
internal sealed class WebhookOutbox(AnewHrDbContext context) : IWebhookOutbox
{
    public Task QueueAsync(WebhookEventDraft draft, CancellationToken cancellationToken) => QueueManyAsync([draft], cancellationToken);

    public async Task QueueManyAsync(IReadOnlyList<WebhookEventDraft> drafts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        if (drafts.Count == 0)
        {
            return;
        }

        Guid tenantId = context.CurrentTenantId ?? throw new InvalidOperationException("Events are queued for the signed-in organization only.");
        List<Guid> active = await context.Database.SqlQuery<Guid>(
            $"""
            SELECT id AS "Value" FROM webhook_endpoints
            WHERE tenant_id = {tenantId} AND status = 'Active'
            ORDER BY id
            FOR SHARE
            """).ToListAsync(cancellationToken);
        if (active.Count == 0)
        {
            return;
        }

        // Held by the share lock above: what they subscribe to cannot change before this transaction ends.
        List<SubscribedEndpoint> endpoints = await context.WebhookEndpoints.AsNoTracking()
            .Where(e => active.Contains(e.Id))
            .OrderBy(e => e.Id)
            .Select(e => new SubscribedEndpoint(e.Id, e.SendsApplicationCreated, e.SendsStageChanged))
            .ToListAsync(cancellationToken);
        if (!drafts.Any(d => endpoints.Any(e => e.Sends(d.Type))))
        {
            return;
        }

        Guid[] positionIds = [.. drafts.Select(d => d.PositionId).Distinct()];
        Dictionary<Guid, string> positions = await context.Positions.AsNoTracking()
            .Where(p => positionIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.BusinessId, cancellationToken);

        DateTimeOffset now = drafts.Max(d => d.OccurredAt);
        int deliveries = drafts.Sum(d => endpoints.Count(e => e.Sends(d.Type)));
        Queue<Guid> eventIds = new(Enumerable.Range(0, drafts.Count).Select(_ => Guid.CreateVersion7(now)).Order());
        Queue<Guid> deliveryIds = new(Enumerable.Range(0, deliveries).Select(_ => Guid.CreateVersion7(now)).Order());
        foreach (WebhookEventDraft draft in drafts)
        {
            SubscribedEndpoint[] subscribed = [.. endpoints.Where(e => e.Sends(draft.Type))];
            if (subscribed.Length == 0)
            {
                continue;
            }

            string positionBusinessId = positions.TryGetValue(draft.PositionId, out string? found)
                ? found
                : throw new InvalidOperationException("An event names a position of another organization or none.");
            WebhookEvent webhookEvent = draft.Type == WebhookEventType.ApplicationCreated
                ? WebhookEvent.ApplicationCreated(eventIds.Dequeue(), tenantId, draft.OccurredAt, positionBusinessId, draft.CandidateBusinessId, draft.Stage!.Value)
                : WebhookEvent.StageChanged(eventIds.Dequeue(), tenantId, draft.OccurredAt, positionBusinessId, draft.CandidateBusinessId, draft.From!.Value, draft.To!.Value);
            context.WebhookEvents.Add(webhookEvent);
            foreach (SubscribedEndpoint endpoint in subscribed)
            {
                context.WebhookDeliveries.Add(new WebhookDelivery(deliveryIds.Dequeue(), tenantId, webhookEvent.Id, endpoint.Id, draft.OccurredAt.ToUniversalTime()));
            }
        }
    }

    private sealed record SubscribedEndpoint(Guid Id, bool SendsApplicationCreated, bool SendsStageChanged)
    {
        public bool Sends(WebhookEventType type) => type == WebhookEventType.ApplicationCreated ? SendsApplicationCreated : SendsStageChanged;
    }
}
