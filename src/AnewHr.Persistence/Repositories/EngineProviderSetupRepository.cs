using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Engine;
using AnewHr.Persistence.Configurations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class EngineProviderSetupRepository(AnewHrDbContext context) : IEngineProviderSetupRepository
{
    // Through the tenant filter (A7): another organization's set-up is never found (S4, BR-09).
    public Task<EngineProviderSetup?> FindAsync(CancellationToken cancellationToken) =>
        context.EngineProviderSetups.SingleOrDefaultAsync(cancellationToken);

    public void Add(EngineProviderSetup setup) => context.EngineProviderSetups.Add(setup);

    public void Remove(EngineProviderSetup setup) => context.EngineProviderSetups.Remove(setup);

    public uint VersionOf(EngineProviderSetup setup) => context.Entry(setup).Property<uint>(EngineProviderSetupConfiguration.Version).CurrentValue;

    public async Task<bool> TryRecordTestAsync(Guid tenantId, uint testedVersion, ConnectionTestOutcome outcome, DateTimeOffset at, CancellationToken cancellationToken)
    {
        // One conditional statement (Known traps, spec 0002): kept only if the row is still the version tested; a
        // replaced key, a changed model or a removal meanwhile leaves no row to update. The tenant is written
        // explicitly: raw SQL skips the tenant filter (Known traps).
        string outcomeName = outcome.ToString();
        string version = testedVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);
        DateTimeOffset utc = at.ToUniversalTime();
        int updated = await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE engine_provider_setups SET last_test_outcome = {outcomeName}, last_tested_at = {utc} WHERE tenant_id = {tenantId} AND xmin::text = {version}",
            cancellationToken);
        return updated == 1;
    }
}
