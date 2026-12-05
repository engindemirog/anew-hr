using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Persistence;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// A migrated installation (setup done through the API) and the real persistence services as its
/// Administrator sees them: repository-level statements proven on PostgreSQL one at a time, not
/// only through a race (lessons of spec 0004, L-a and F-1).
/// </summary>
public sealed class PersistenceBed : IAsyncDisposable
{
    private PersistenceBed(string connectionString, AnewHrApiFactory factory, ServiceProvider services, User administrator)
    {
        ConnectionString = connectionString;
        Factory = factory;
        Services = services;
        Administrator = administrator;
    }

    /// <summary>The application identity's connection to this installation.</summary>
    public string ConnectionString { get; }

    public AnewHrApiFactory Factory { get; }

    public ServiceProvider Services { get; }

    public User Administrator { get; }

    public static async Task<PersistenceBed> InstallAsync(string connectionString)
    {
        var factory = new AnewHrApiFactory(connectionString, migrate: true);
        await new AuthApi(factory.CreateApiClient()).SetupAsync(email: "ada@acme.test");
        User administrator = await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(TestContext.Current.CancellationToken));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName}"] = connectionString })
            .Build();
        ServiceProvider services = new ServiceCollection()
            .AddPersistenceServices(configuration)
            .AddScoped<ICurrentUser>(_ => new SignedIn(administrator))
            .BuildServiceProvider();
        return new PersistenceBed(connectionString, factory, services, administrator);
    }

    /// <summary>Saves entities straight through the context, as the given login's tenant.</summary>
    public async Task StoreAsync(params object[] entities)
    {
        using IServiceScope scope = Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        context.AddRange(entities);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async Task<T> ReadAsync<T>(Func<AnewHrDbContext, Task<T>> query)
    {
        using IServiceScope scope = Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AnewHrDbContext>());
    }

    /// <summary>
    /// Runs a statement as the owner identity, which holds every right on its tables (spec 0012): what refuses it
    /// there is the database's own rule (an append-only trigger), not a missing right.
    /// </summary>
    public Task<int> AsOwnerAsync(string sql) => TestIdentities.ExecuteAsync(TestIdentities.OwnerOf(ConnectionString), sql);

    public User NewUser(string email, Role role = Role.Employee, UserStatus status = UserStatus.Active)
    {
        User user = status == UserStatus.Invited
            ? User.Invite(Guid.CreateVersion7(), Administrator.TenantId, email, email, role, DateTimeOffset.UtcNow)
            : new User(Guid.CreateVersion7(), Administrator.TenantId, email, email, "hash", role, DateTimeOffset.UtcNow);
        if (status == UserStatus.Deactivated)
        {
            user.Deactivate();
        }

        return user;
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await Factory.DisposeAsync();
    }

    private sealed class SignedIn(User user) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId => user.Id;

        public Guid? TenantId => user.TenantId;

        public Guid? SessionId => null;

        public Role? Role => user.Role;
    }
}
