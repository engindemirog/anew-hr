using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Seeds data no API creates yet (a second tenant, staff of other roles; user management is spec 0005)
/// straight through the real DbContext and password hasher.
/// </summary>
public static class TestTenants
{
    public static async Task<Tenant> AddTenantAsync(AnewHrApiFactory factory, string name)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        var tenant = new Tenant(Guid.CreateVersion7(), name, DateTimeOffset.UtcNow);
        context.Tenants.Add(tenant);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return tenant;
    }

    public static async Task<User> AddUserAsync(AnewHrApiFactory factory, Guid tenantId, string fullName, string email, Role role, string password = AuthApi.StrongPassword)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        string hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(password);
        var user = new User(Guid.CreateVersion7(), tenantId, fullName, email, hash, role, DateTimeOffset.UtcNow);
        context.Users.Add(user);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return user;
    }

    public static async Task<Guid> SetupTenantIdAsync(AnewHrApiFactory factory)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AnewHrDbContext>().Tenants.Select(t => t.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    public static async Task<T> QueryAsync<T>(AnewHrApiFactory factory, Func<AnewHrDbContext, Task<T>> query)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AnewHrDbContext>());
    }
}
