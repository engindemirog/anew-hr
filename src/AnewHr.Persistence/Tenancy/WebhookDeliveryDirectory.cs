using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AnewHr.Persistence.Tenancy;

/// <summary>
/// Spec 0024: the webhook worker's delivery queue across organizations. The worker runs with nobody signed in and serves
/// every organization, so this directory reads and writes deliveries before an organization is known — a listed bypass
/// of the tenant filter (A7, <c>TenantFilterTests</c>). Every row it touches carries its tenant, and the endpoint and the
/// event are joined on the delivery's own tenant, so one organization's event never goes to another's endpoint.
/// </summary>
internal sealed class WebhookDeliveryDirectory(AnewHrDbContext context) : IWebhookDeliveryDirectory
{
    /// <summary>Claims of every worker process are serialized on this transaction-scoped advisory lock (minute budget).</summary>
    private const long ClaimLock = 0x5745_4248_4F4F_4B53; // "WEBHOOKS"

    public async Task<IReadOnlyList<ClaimedDelivery>> ClaimAsync(DateTimeOffset now, int endpoints, int perEndpoint, IReadOnlyCollection<Guid> busyEndpoints, CancellationToken cancellationToken)
    {
        DateTimeOffset utcNow = now.ToUniversalTime();
        DateTimeOffset since = utcNow - TimeSpan.FromMinutes(1);
        DateTimeOffset leaseUntil = utcNow + IWebhookDeliveryDirectory.Lease;
        Guid token = Guid.NewGuid();
        Guid[] busy = [.. busyEndpoints];
        int budget = IWebhookDeliveryDirectory.PerEndpointPerMinute;

        List<Guid> claimed;
        await using (IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken))
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({ClaimLock})", cancellationToken);

            // Rationale (A7): no organization is known here. Each delivery is joined to its endpoint on its own tenant.
            // The budget counts the endpoint's attempts of the last minute and the deliveries held right now; a delivery
            // is picked only while its rank among the endpoint's due ones fits what the budget leaves and the per-pass cap.
            claimed = await context.Database.SqlQuery<Guid>(
                $"""
                WITH due AS (
                    SELECT d.id, d.endpoint_id, d.next_attempt_at,
                           row_number() OVER (PARTITION BY d.endpoint_id ORDER BY d.next_attempt_at, d.id) AS rank
                    FROM webhook_deliveries d
                    JOIN webhook_endpoints e ON e.id = d.endpoint_id AND e.tenant_id = d.tenant_id
                    WHERE d.status = 'Pending' AND d.next_attempt_at <= {utcNow}
                      AND (d.lease_until IS NULL OR d.lease_until <= {utcNow})
                      AND e.status = 'Active'
                      AND NOT (d.endpoint_id = ANY ({busy}))
                ), budgeted AS (
                    SELECT due.id, due.endpoint_id, due.next_attempt_at
                    FROM due
                    CROSS JOIN LATERAL (
                        SELECT {budget}
                            - (SELECT count(*) FROM webhook_attempt_records a WHERE a.endpoint_id = due.endpoint_id AND a.at > {since})
                            - (SELECT count(*) FROM webhook_deliveries h WHERE h.endpoint_id = due.endpoint_id AND h.status = 'Pending' AND h.lease_until > {utcNow}) AS left_over
                    ) b
                    WHERE due.rank <= least(b.left_over, {perEndpoint})
                ), chosen_endpoints AS (
                    SELECT endpoint_id FROM budgeted GROUP BY endpoint_id ORDER BY min(next_attempt_at), endpoint_id LIMIT {endpoints}
                ), picked AS (
                    SELECT d.id FROM webhook_deliveries d
                    JOIN budgeted ON budgeted.id = d.id
                    JOIN chosen_endpoints c ON c.endpoint_id = budgeted.endpoint_id
                    FOR UPDATE OF d SKIP LOCKED
                )
                UPDATE webhook_deliveries d
                SET lease_until = {leaseUntil}, lease_token = {token}
                FROM picked
                WHERE d.id = picked.id AND d.status = 'Pending' AND (d.lease_until IS NULL OR d.lease_until <= {utcNow})
                RETURNING d.id AS "Value"
                """).ToListAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        if (claimed.Count == 0)
        {
            return [];
        }

        // Rationale (A7): as above; the event and endpoint are read on the delivery's own tenant.
        return await (from delivery in context.WebhookDeliveries.IgnoreQueryFilters().AsNoTracking()
                      join webhookEvent in context.WebhookEvents.IgnoreQueryFilters().AsNoTracking()
                          on new { Id = delivery.EventId, delivery.TenantId } equals new { webhookEvent.Id, webhookEvent.TenantId }
                      join endpoint in context.WebhookEndpoints.IgnoreQueryFilters().AsNoTracking()
                          on new { Id = delivery.EndpointId, delivery.TenantId } equals new { endpoint.Id, endpoint.TenantId }
                      where claimed.Contains(delivery.Id) && delivery.LeaseToken == token && endpoint.SealedSecret != null
                      orderby delivery.EndpointId, delivery.NextAttemptAt, delivery.Id
                      select new ClaimedDelivery(delivery.Id, delivery.TenantId, delivery.EndpointId, delivery.Attempts, token, webhookEvent, endpoint.Url, endpoint.SealedSecret!))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> StillHeldAsync(Guid deliveryId, Guid leaseToken, CancellationToken cancellationToken) =>
        // Rationale (A7): the worker has no organization; the token was issued to this claim alone.
        context.WebhookDeliveries.IgnoreQueryFilters().AnyAsync(d => d.Id == deliveryId && d.LeaseToken == leaseToken && d.Status == WebhookDeliveryStatus.Pending, cancellationToken);

    public async Task<bool> FinishAsync(Guid deliveryId, Guid leaseToken, DeliveryFinish finish, WebhookAttemptRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(finish);
        ArgumentNullException.ThrowIfNull(record);
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        context.WebhookAttemptRecords.Add(record);
        await context.SaveChangesAsync(cancellationToken);

        // Rationale (A7): as above. Only while this claim's token holds: a claim cancelled or taken over is not overwritten.
        int updated = await context.WebhookDeliveries.IgnoreQueryFilters()
            .Where(d => d.Id == deliveryId && d.LeaseToken == leaseToken && d.Status == WebhookDeliveryStatus.Pending)
            .ExecuteUpdateAsync(
                set =>
                {
                    set.SetProperty(d => d.Status, finish.Status).SetProperty(d => d.Attempts, d => d.Attempts + 1);
                    if (finish.NextAttemptAt is { } next)
                    {
                        set.SetProperty(d => d.NextAttemptAt, next);
                    }

                    set
                    .SetProperty(d => d.LastOutcome, finish.Outcome)
                    .SetProperty(d => d.LastStatusCode, finish.StatusCode)
                    .SetProperty(d => d.LastAttemptAt, finish.At)
                    .SetProperty(d => d.LeaseUntil, (DateTimeOffset?)null)
                    .SetProperty(d => d.LeaseToken, (Guid?)null);
                },
                cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return updated == 1;
    }
}
