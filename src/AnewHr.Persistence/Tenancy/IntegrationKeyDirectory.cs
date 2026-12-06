using AnewHr.Application.Common.Persistence;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Tenancy;

/// <summary>
/// Spec 0023: the integration key check starts before any organization is known — the presented key's public
/// identifier is what identifies it. One lookup by a unique column, one key, never a list; it answers what the check
/// needs and nothing else (no name, no creator).
/// </summary>
internal sealed class IntegrationKeyDirectory(AnewHrDbContext context) : IIntegrationKeyDirectory
{
    public Task<StoredIntegrationKey?> FindAsync(string publicId, CancellationToken cancellationToken) =>
        // Rationale (A7): the organization is not known yet; the public identifier is unique across the installation
        // (ux_integration_keys_public_id), and the key found names its organization, which then scopes everything.
        context.IntegrationKeys.IgnoreQueryFilters().AsNoTracking()
            .Where(k => k.PublicId == publicId)
            .Select(k => new StoredIntegrationKey(k.Id, k.TenantId, k.SecretHash, k.ReadPositions, k.ReadApplications, k.ExpiresAt, k.RevokedAt))
            .SingleOrDefaultAsync(cancellationToken);
}
