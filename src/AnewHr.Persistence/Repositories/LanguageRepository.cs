using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Localization;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class LanguageRepository(AnewHrDbContext context) : ILanguageRepository
{
    public async Task LockOrganizationAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {tenantId} FOR UPDATE", cancellationToken);
    }

    public async Task<IReadOnlyList<Language>> ListActiveAsync(CancellationToken cancellationToken) =>
        await context.Languages.AsNoTracking()
            .Where(l => l.RemovedAt == null)
            .OrderByDescending(l => l.IsBuiltIn).ThenBy(l => l.Tag)
            .ToListAsync(cancellationToken);

    public Task<Language?> FindAsync(string tag, CancellationToken cancellationToken) =>
        context.Languages.SingleOrDefaultAsync(l => l.Tag == tag, cancellationToken);

    public Task<Language?> FindDefaultAsync(CancellationToken cancellationToken) =>
        context.Languages.SingleOrDefaultAsync(l => l.IsDefault && l.RemovedAt == null, cancellationToken);

    public async Task<bool> HoldActiveAsync(Guid tenantId, string tag, CancellationToken cancellationToken)
    {
        RequireTransaction();

        // The tenant is written into the locking statement itself (review round 1, L-1): the tenant filter
        // wraps the raw statement from outside, and FOR SHARE in a sub-select may lock every row the inner
        // statement reads, so without it one organization's choice could hold another's removal. FOR SHARE
        // waits for a removal in progress; READ COMMITTED then re-checks removed_at on the row it committed.
        List<Language> held = await context.Languages
            .FromSqlInterpolated($"SELECT * FROM languages WHERE tenant_id = {tenantId} AND tag = {tag} AND removed_at IS NULL FOR SHARE")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return held.Count == 1;
    }

    public void Add(Language language) => context.Languages.Add(language);

    public Task<int> MoveUsersToDefaultAsync(string tag, CancellationToken cancellationToken) =>
        context.Users.Where(u => u.PreferredLanguage == tag)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.PreferredLanguage, (string?)null), cancellationToken);

    private void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("This language lock only holds inside a transaction.");
        }
    }
}
