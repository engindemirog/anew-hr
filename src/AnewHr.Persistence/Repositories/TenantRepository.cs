using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Tenancy;
using AnewHr.Persistence.Contexts;
using AnewHr.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class TenantRepository(AnewHrDbContext context) : ITenantRepository
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken) => context.Tenants.AnyAsync(cancellationToken);

    public void AddFirstTenant(Tenant tenant)
    {
        context.Tenants.Add(tenant);
        context.SetupLocks.Add(new SetupLock { TenantId = tenant.Id });
    }

    public Task<Tenant?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Tenants.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
}
