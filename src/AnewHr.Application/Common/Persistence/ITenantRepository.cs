using AnewHr.Domain.Tenancy;

namespace AnewHr.Application.Common.Persistence;

public interface ITenantRepository
{
    Task<bool> AnyAsync(CancellationToken cancellationToken);

    /// <summary>Adds the installation's first tenant and claims the one-time setup, so a concurrent setup collides on save.</summary>
    void AddFirstTenant(Tenant tenant);

    Task<Tenant?> FindAsync(Guid id, CancellationToken cancellationToken);
}
