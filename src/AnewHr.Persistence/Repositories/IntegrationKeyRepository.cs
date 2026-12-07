using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Spec 0023: the current organization's integration keys (tenant filter, A7). The list never reads the hash; names
/// are Identity's own users (the module owns both). Revoking is one conditional statement (Known traps, spec 0002).
/// </summary>
internal sealed class IntegrationKeyRepository(AnewHrDbContext context) : IIntegrationKeyRepository
{
    public async Task<IReadOnlyList<IntegrationKeyRow>> ListAsync(CancellationToken cancellationToken) =>
        await (from key in context.IntegrationKeys.AsNoTracking()
               join creator in context.Users.AsNoTracking() on key.CreatedByUserId equals creator.Id
               join revoker in context.Users.AsNoTracking() on key.RevokedByUserId equals (Guid?)revoker.Id into revokers
               from revoker in revokers.DefaultIfEmpty()
               select new IntegrationKeyRow(
                   key.Id,
                   key.Name,
                   key.PublicId,
                   key.ReadPositions,
                   key.ReadApplications,
                   key.CreatedAt,
                   creator.FullName,
                   key.ExpiresAt,
                   key.RevokedAt,
                   revoker == null ? null : revoker.FullName,
                   context.IntegrationCallRecords.Where(r => r.KeyId == key.Id).Max(r => (DateTimeOffset?)r.At)))
            .ToListAsync(cancellationToken);

    public Task<int> CountActiveAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        context.IntegrationKeys.CountAsync(k => k.RevokedAt == null && k.ExpiresAt > now, cancellationToken);

    public Task<bool> ActiveNameExistsAsync(string name, DateTimeOffset now, CancellationToken cancellationToken) =>
        // lower() on both sides, in the database: one folding for the stored and the typed name.
        context.IntegrationKeys.AnyAsync(k => k.RevokedAt == null && k.ExpiresAt > now && k.Name.ToLower() == name.ToLower(), cancellationToken);

    public void Add(IntegrationKey key) => context.IntegrationKeys.Add(key);

    public async Task<bool?> RevokeAsync(Guid keyId, Guid actorUserId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        int revoked = await context.IntegrationKeys
            .Where(k => k.Id == keyId && k.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(k => k.RevokedAt, at).SetProperty(k => k.RevokedByUserId, actorUserId), cancellationToken);
        if (revoked == 1)
        {
            return true;
        }

        return await context.IntegrationKeys.AnyAsync(k => k.Id == keyId, cancellationToken) ? false : null;
    }
}
