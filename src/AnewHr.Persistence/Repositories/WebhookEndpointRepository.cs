using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Integrations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Spec 0024: the current organization's webhook endpoints (tenant filter, A7). The list never reads the sealed secret;
/// status changes and cancelling are single conditional statements (Known traps, spec 0002).
/// </summary>
internal sealed class WebhookEndpointRepository(AnewHrDbContext context) : IWebhookEndpointRepository
{
    public async Task<IReadOnlyList<WebhookEndpointRow>> ListAsync(CancellationToken cancellationToken) =>
        await (from endpoint in context.WebhookEndpoints.AsNoTracking()
               join creator in context.Users.AsNoTracking() on endpoint.CreatedByUserId equals creator.Id
               join changer in context.Users.AsNoTracking() on endpoint.StatusChangedByUserId equals (Guid?)changer.Id into changers
               from changer in changers.DefaultIfEmpty()
               let last = context.WebhookDeliveries.Where(d => d.EndpointId == endpoint.Id).OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id).FirstOrDefault()
               select new WebhookEndpointRow(
                   endpoint.Id,
                   endpoint.Name,
                   endpoint.Url,
                   endpoint.SendsApplicationCreated,
                   endpoint.SendsStageChanged,
                   endpoint.CreatedAt,
                   creator.FullName,
                   endpoint.Status,
                   endpoint.StatusChangedAt,
                   changer == null ? null : changer.FullName,
                   last == null ? null : last.LastAttemptAt ?? last.CreatedAt,
                   last == null ? null : last.Status))
            .ToListAsync(cancellationToken);

    public Task<WebhookEndpointState?> FindAsync(Guid endpointId, CancellationToken cancellationToken) =>
        context.WebhookEndpoints.AsNoTracking()
            .Where(e => e.Id == endpointId)
            .Select(e => new WebhookEndpointState(e.Id, e.Name, e.Url, e.Status))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<int> CountNotDeletedAsync(CancellationToken cancellationToken) =>
        context.WebhookEndpoints.CountAsync(e => e.Status != WebhookEndpointStatus.Deleted, cancellationToken);

    public Task<bool> NameInUseAsync(string name, CancellationToken cancellationToken) =>
        // lower() on both sides, in the database: one folding for the stored and the typed name (as the unique index).
        context.WebhookEndpoints.AnyAsync(e => e.Status != WebhookEndpointStatus.Deleted && e.Name.ToLower() == name.ToLower(), cancellationToken);

    public void Add(WebhookEndpoint endpoint) => context.WebhookEndpoints.Add(endpoint);

    public async Task<bool?> ChangeStatusAsync(Guid endpointId, WebhookEndpointStatus[] from, WebhookEndpointStatus to, Guid actorUserId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        IQueryable<WebhookEndpoint> target = context.WebhookEndpoints.Where(e => e.Id == endpointId && from.Contains(e.Status));
        int changed = to == WebhookEndpointStatus.Deleted
            ? await target.ExecuteUpdateAsync(
                set => set.SetProperty(e => e.Status, to).SetProperty(e => e.SealedSecret, (string?)null)
                    .SetProperty(e => e.StatusChangedAt, at).SetProperty(e => e.StatusChangedByUserId, actorUserId),
                cancellationToken)
            : await target.ExecuteUpdateAsync(
                set => set.SetProperty(e => e.Status, to).SetProperty(e => e.StatusChangedAt, at).SetProperty(e => e.StatusChangedByUserId, actorUserId),
                cancellationToken);
        if (changed == 1)
        {
            return true;
        }

        return await context.WebhookEndpoints.AnyAsync(e => e.Id == endpointId, cancellationToken) ? false : null;
    }

    public Task<int> CancelPendingAsync(Guid endpointId, CancellationToken cancellationToken) =>
        context.WebhookDeliveries
            .Where(d => d.EndpointId == endpointId && d.Status == WebhookDeliveryStatus.Pending)
            .ExecuteUpdateAsync(
                // The lease is kept: an attempt already on the wire then counts itself on the cancelled delivery (VERIFY
                // round 1, F-5). A cancelled delivery is never claimed again, so the lease holds nothing back.
                set => set.SetProperty(d => d.Status, WebhookDeliveryStatus.Cancelled),
                cancellationToken);
}
