using AnewHr.Application.Common.Integrations;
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
        int lanesPerOrganization = IWebhookDeliveryDirectory.LanesPerOrganization;
        string timedOut = nameof(WebhookOutcome.TimedOut);

        List<Guid> claimed;
        await using (IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken))
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({ClaimLock})", cancellationToken);

            // Rationale (A7): no organization is known here. Each delivery is joined to its endpoint on its own tenant.
            // Per endpoint, once (review round 1, L-2): whether it has a delivery ready (due, not held, endpoint Active,
            // no lane here), how many it may take — the per-pass cap, 1 when its last attempt timed out, and what its
            // minute budget leaves after the attempts of the last 60 s and the deliveries held right now (any process) —
            // and when it was last served. Fairness (review round 1, M-1): each organization's ready endpoints take turns,
            // the least recently served first; every organization's first turn comes before any second turn; and while
            // more than one organization has an endpoint ready, an organization holds at most LanesPerOrganization (2)
            // lanes, its endpoints held right now (here or in another process) counting. Then each chosen endpoint's
            // oldest due deliveries are taken, skipping rows another claimer has locked.
            claimed = await context.Database.SqlQuery<Guid>(
                $"""
                WITH ready AS (
                    SELECT d.endpoint_id, d.tenant_id
                    FROM webhook_deliveries d
                    JOIN webhook_endpoints e ON e.id = d.endpoint_id AND e.tenant_id = d.tenant_id
                    WHERE d.status = 'Pending' AND d.next_attempt_at <= {utcNow}
                      AND (d.lease_until IS NULL OR d.lease_until <= {utcNow})
                      AND e.status = 'Active'
                      AND NOT (d.endpoint_id = ANY ({busy}))
                    GROUP BY d.endpoint_id, d.tenant_id
                ), held AS (
                    SELECT h.endpoint_id, h.tenant_id, count(*) AS deliveries
                    FROM webhook_deliveries h
                    WHERE h.status = 'Pending' AND h.lease_until IS NOT NULL AND h.lease_until > {utcNow}
                    GROUP BY h.endpoint_id, h.tenant_id
                ), budgets AS (
                    SELECT r.endpoint_id, r.tenant_id, last.at AS last_attempt_at,
                           least(
                               CASE WHEN last.outcome = {timedOut} THEN 1 ELSE {perEndpoint} END,
                               {budget}
                                   - (SELECT count(*) FROM webhook_attempt_records a WHERE a.endpoint_id = r.endpoint_id AND a.at > {since})
                                   - coalesce(held.deliveries, 0)) AS take
                    FROM ready r
                    LEFT JOIN held ON held.endpoint_id = r.endpoint_id
                    LEFT JOIN LATERAL (
                        SELECT a.at, a.outcome FROM webhook_attempt_records a WHERE a.endpoint_id = r.endpoint_id ORDER BY a.at DESC, a.id DESC LIMIT 1
                    ) last ON true
                ), eligible AS (
                    SELECT b.endpoint_id, b.tenant_id, b.take, b.last_attempt_at,
                           row_number() OVER (PARTITION BY b.tenant_id ORDER BY b.last_attempt_at NULLS FIRST, b.endpoint_id) AS turn
                    FROM budgets b
                    WHERE b.take > 0
                ), running AS (
                    SELECT e.tenant_id, count(*) AS lanes
                    FROM webhook_endpoints e
                    WHERE e.id = ANY ({busy}) OR e.id IN (SELECT held.endpoint_id FROM held WHERE held.tenant_id = e.tenant_id)
                    GROUP BY e.tenant_id
                ), chosen AS (
                    SELECT el.endpoint_id, el.take
                    FROM eligible el
                    LEFT JOIN running ON running.tenant_id = el.tenant_id
                    WHERE (SELECT count(DISTINCT tenant_id) FROM eligible) = 1
                       OR coalesce(running.lanes, 0) + el.turn <= {lanesPerOrganization}
                    ORDER BY el.turn, el.last_attempt_at NULLS FIRST, el.endpoint_id
                    LIMIT {endpoints}
                ), picked AS (
                    SELECT p.id
                    FROM chosen c
                    CROSS JOIN LATERAL (
                        SELECT d.id
                        FROM webhook_deliveries d
                        WHERE d.endpoint_id = c.endpoint_id AND d.status = 'Pending' AND d.next_attempt_at <= {utcNow}
                          AND (d.lease_until IS NULL OR d.lease_until <= {utcNow})
                        ORDER BY d.next_attempt_at, d.id
                        LIMIT c.take
                        FOR UPDATE OF d SKIP LOCKED
                    ) p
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

    public Task<bool> StillHeldAsync(Guid deliveryId, Guid leaseToken, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The lease must outlast one more attempt (review round 1, L-1): otherwise another process may take it meanwhile.
        DateTimeOffset outlasts = now.ToUniversalTime() + IWebhookSender.AttemptTimeout;

        // Rationale (A7): the worker has no organization; the token was issued to this claim alone.
        return context.WebhookDeliveries.IgnoreQueryFilters().AnyAsync(
            d => d.Id == deliveryId && d.LeaseToken == leaseToken && d.Status == WebhookDeliveryStatus.Pending && d.LeaseUntil > outlasts,
            cancellationToken);
    }

    public async Task<WebhookDeliveryStatus?> FinishAsync(Guid deliveryId, Guid leaseToken, DeliveryFinish finish, WebhookAttemptRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(finish);
        ArgumentNullException.ThrowIfNull(record);
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        context.WebhookAttemptRecords.Add(record);
        await context.SaveChangesAsync(cancellationToken);

        // Rationale (A7): as above. Only while this claim's token holds: a claim taken over is not overwritten.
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
        WebhookDeliveryStatus? now = updated == 1 ? finish.Status : null;
        if (now is null)
        {
            // Cancelled while this attempt was on the wire (a disable or delete keeps the claim's token): the attempt is
            // counted on the delivery, which stays Cancelled and is never due again (VERIFY round 1, F-5).
            int counted = await context.WebhookDeliveries.IgnoreQueryFilters()
                .Where(d => d.Id == deliveryId && d.LeaseToken == leaseToken && d.Status == WebhookDeliveryStatus.Cancelled)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(d => d.Attempts, d => d.Attempts + 1)
                        .SetProperty(d => d.LastOutcome, finish.Outcome)
                        .SetProperty(d => d.LastStatusCode, finish.StatusCode)
                        .SetProperty(d => d.LastAttemptAt, finish.At)
                        .SetProperty(d => d.LeaseUntil, (DateTimeOffset?)null)
                        .SetProperty(d => d.LeaseToken, (Guid?)null),
                    cancellationToken);
            now = counted == 1 ? WebhookDeliveryStatus.Cancelled : null;
        }

        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return now;
    }
}
