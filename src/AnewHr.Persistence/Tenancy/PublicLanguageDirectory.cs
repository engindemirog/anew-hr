using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Localization;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Tenancy;

/// <summary>
/// Bypasses the tenant filter (A7) for the languages Setup and Sign in show before anyone is signed in
/// (spec 0006, AC-2, AC-7). Every lookup is limited to one organization, named by the caller: the
/// signed-in person's own, or the installation's (the one setup created, B-13). Names and product
/// texts only; nothing personal.
/// </summary>
internal sealed class PublicLanguageDirectory(AnewHrDbContext context) : IPublicLanguageDirectory
{
    public async Task<Guid?> InstallationTenantAsync(CancellationToken cancellationToken) =>
        // The setup claim names the installation's organization; a second tenant (tests only, B-13) never takes its place.
        (await context.SetupLocks.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.TenantId;

    public async Task<IReadOnlyList<Language>> ListActiveAsync(Guid tenantId, CancellationToken cancellationToken) =>
        // Rationale (A7): no session yet; the one organization asked for.
        await context.Languages.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.RemovedAt == null)
            .OrderByDescending(l => l.IsBuiltIn).ThenBy(l => l.Tag)
            .ToListAsync(cancellationToken);

    public Task<Language?> FindActiveAsync(Guid tenantId, string tag, CancellationToken cancellationToken) =>
        // Rationale (A7): no session yet; the one organization asked for, by its unique tag.
        context.Languages.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(l => l.TenantId == tenantId && l.Tag == tag && l.RemovedAt == null, cancellationToken);

    public async Task<IReadOnlyDictionary<string, string>> TextsAsync(Guid tenantId, string tag, CancellationToken cancellationToken) =>
        // Rationale (A7): no session yet; the texts of one language of the one organization asked for.
        await context.Translations.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.TenantId == tenantId && t.LanguageTag == tag)
            .ToDictionaryAsync(t => t.Key, t => t.Text, StringComparer.Ordinal, cancellationToken);
}
