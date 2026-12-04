using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>
/// Review round 2, L-a: the two conditional updates that keep an enabled factor on the scanned
/// secret (review round 1, L-1), proven on PostgreSQL one at a time rather than only through a race.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SecondFactorRepositoryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class SignedIn(User user) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId => user.Id;

        public Guid? TenantId => user.TenantId;

        public Guid? SessionId => null;

        public Role? Role => user.Role;
    }

    /// <summary>A migrated installation with one login, and the persistence services as that login sees them.</summary>
    private async Task<(AnewHrApiFactory Factory, ServiceProvider Services, User User)> InstalledAsync(string connectionString)
    {
        var factory = new AnewHrApiFactory(connectionString, migrate: true);
        await new AuthApi(factory.CreateApiClient()).SetupAsync(email: "ada@acme.test");
        User user = await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(Ct));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName}"] = connectionString })
            .Build();
        ServiceProvider services = new ServiceCollection()
            .AddPersistenceServices(configuration)
            .AddScoped<ICurrentUser>(_ => new SignedIn(user))
            .BuildServiceProvider();
        return (factory, services, user);
    }

    private static async Task<SecondFactor> StoreAsync(ServiceProvider services, SecondFactor factor)
    {
        using IServiceScope scope = services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        context.SecondFactors.Add(factor);
        await context.SaveChangesAsync(Ct);
        return factor;
    }

    private static async Task<SecondFactor> ReadAsync(ServiceProvider services, Guid userId)
    {
        using IServiceScope scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AnewHrDbContext>().SecondFactors.AsNoTracking().SingleAsync(f => f.UserId == userId, Ct);
    }

    [Fact]
    public async Task Replacing_the_secret_of_an_enabled_factor_changes_nothing()
    {
        string connectionString = postgres.NewInstallation();
        (AnewHrApiFactory factory, ServiceProvider services, User user) = await InstalledAsync(connectionString);
        await using AnewHrApiFactory _ = factory;
        await using ServiceProvider __ = services;
        var enabled = new SecondFactor(user.Id, user.TenantId, "k1.scanned", DateTimeOffset.UtcNow);
        enabled.TryEnable(100, DateTimeOffset.UtcNow);
        await StoreAsync(services, enabled);

        using IServiceScope scope = services.CreateScope();
        bool replaced = await scope.ServiceProvider.GetRequiredService<ISecondFactorRepository>()
            .TryReplacePendingSecretAsync(user.Id, "k1.unscanned", DateTimeOffset.UtcNow, Ct);

        replaced.ShouldBeFalse();
        SecondFactor stored = await ReadAsync(services, user.Id);
        stored.ProtectedSecret.ShouldBe("k1.scanned");
        stored.LastAcceptedStep.ShouldBe(100);
    }

    [Fact]
    public async Task Enabling_with_a_stale_ciphertext_changes_nothing()
    {
        string connectionString = postgres.NewInstallation();
        (AnewHrApiFactory factory, ServiceProvider services, User user) = await InstalledAsync(connectionString);
        await using AnewHrApiFactory _ = factory;
        await using ServiceProvider __ = services;
        await StoreAsync(services, new SecondFactor(user.Id, user.TenantId, "k1.restarted", DateTimeOffset.UtcNow));

        using IServiceScope scope = services.CreateScope();
        bool enabled = await scope.ServiceProvider.GetRequiredService<ISecondFactorRepository>()
            .TryEnableAsync(user.Id, "k1.checked-earlier", 100, DateTimeOffset.UtcNow, Ct);

        enabled.ShouldBeFalse();
        SecondFactor stored = await ReadAsync(services, user.Id);
        stored.EnabledAt.ShouldBeNull();
        stored.ProtectedSecret.ShouldBe("k1.restarted");
    }
}
