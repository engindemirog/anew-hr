using System.Net;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// An installation for the engine provider set-up (spec 0013): Acme's Administrator Ada and one person of every other
/// role, and Globex with its own Administrator. The provider is <see cref="FakeProviderAdapter"/> unless the real
/// adapter is asked for, whose network is the host's <see cref="RefusingProviderHandler"/> either way (AC-9).
/// Test keys are plainly fake, never shaped like a real provider key (gitleaks).
/// </summary>
public sealed class EngineInstall : IAsyncDisposable
{
    public const string Url = "/api/v1/engine-provider";
    public const string KeyA = "test-key-acme-organization-0000-7Qx2"; // gitleaks:allow fake provider key fixture, not a credential
    public const string KeyB = "test-key-acme-organization-1111-9zZ1"; // gitleaks:allow fake provider key fixture, not a credential
    public const string GlobexKey = "test-key-globex-organization-2222-4Gg4"; // gitleaks:allow fake provider key fixture, not a credential

    private EngineInstall(string connectionString, AnewHrApiFactory factory, FakeTimeProvider clock, FakeProviderAdapter provider)
    {
        ConnectionString = connectionString;
        Factory = factory;
        Clock = clock;
        Provider = provider;
        Auth = new AuthApi(factory.CreateApiClient());
    }

    /// <summary>The application identity's connection string, the one the product serves with (spec 0012).</summary>
    public string ConnectionString { get; }

    public AnewHrApiFactory Factory { get; }

    public FakeTimeProvider Clock { get; }

    public FakeProviderAdapter Provider { get; }

    public AuthApi Auth { get; }

    public Guid AcmeId { get; private set; }

    public Tenant Globex { get; private set; } = null!;

    public User GlobexAdmin { get; private set; } = null!;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<EngineInstall> CreateAsync(string connectionString, ILoggerProvider? logs = null, bool realAdapter = false)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
        var provider = new FakeProviderAdapter();
        var factory = new AnewHrApiFactory(connectionString, migrate: true, timeProvider: clock, logs: logs, replaceServices: services =>
        {
            if (!realAdapter)
            {
                services.RemoveAll<IEngineProviderAdapter>();
                services.AddSingleton<IEngineProviderAdapter>(provider);
            }
        });
        var install = new EngineInstall(connectionString, factory, clock, provider);
        ApiResult setup = await install.Auth.SetupAsync();
        ((int)setup.Status).ShouldBeLessThan(300, setup.Body);
        install.AcmeId = await TestTenants.SetupTenantIdAsync(factory);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Sena Specialist", "sena@acme.test", Role.HrSpecialist);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Mert Manager", "mert@acme.test", Role.HrManager);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Hilal Hiring", "hilal@acme.test", Role.HiringManager);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Emre Employee", "emre@acme.test", Role.Employee);
        install.Globex = await TestTenants.AddTenantAsync(factory, "Globex");
        install.GlobexAdmin = await TestTenants.AddUserAsync(factory, install.Globex.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        return install;
    }

    public RefusingProviderHandler Network => Factory.ProviderNetwork;

    /// <summary>
    /// Runs a statement as the owner identity, which holds every right on its tables (spec 0012): what refuses it
    /// there is the database's own rule (an append-only trigger), not a missing right.
    /// </summary>
    public Task<int> AsOwnerAsync(string sql) => TestIdentities.ExecuteAsync(TestIdentities.OwnerOf(ConnectionString), sql);

    public async Task<string> TokenAsync(string email = "ada@acme.test")
    {
        ApiResult signedIn = await Auth.SignInFullyAsync(email, Clock);
        signedIn.Status.ShouldBe(HttpStatusCode.OK, signedIn.Body);
        return signedIn.AccessToken;
    }

    public Task<ApiResult> GetAsync(string? token) => Auth.SendAsync(HttpMethod.Get, Url, accessToken: token);

    public Task<ApiResult> SaveAsync(string? token, string? apiKey = KeyA, string? model = "claude-opus-5-5", string? provider = "Anthropic") =>
        Auth.SendAsync(HttpMethod.Put, Url, new { provider, model, apiKey }, token);

    public Task<ApiResult> ChangeModelAsync(string? token, string? model, uint? version) =>
        Auth.SendAsync(HttpMethod.Post, $"{Url}/model", new { model, version }, token);

    public Task<ApiResult> ReplaceKeyAsync(string? token, string? apiKey, uint? version) =>
        Auth.SendAsync(HttpMethod.Post, $"{Url}/key", new { apiKey, version }, token);

    public Task<ApiResult> RemoveAsync(string? token, uint? version) =>
        Auth.SendAsync(HttpMethod.Delete, version is null ? Url : $"{Url}?version={version}", accessToken: token);

    public Task<ApiResult> TestAsync(string? token, uint? version) =>
        Auth.SendAsync(HttpMethod.Post, $"{Url}/test", new { version }, token);

    /// <summary>The six requests of the set-up, each with a plausible body: for the role matrix.</summary>
    public IEnumerable<(string Name, Func<string?, Task<ApiResult>> Send)> Requests(uint version) =>
    [
        ("get", t => GetAsync(t)),
        ("save", t => SaveAsync(t)),
        ("model", t => ChangeModelAsync(t, "claude-sonnet-5-5", version)),
        ("key", t => ReplaceKeyAsync(t, KeyB, version)),
        ("remove", t => RemoveAsync(t, version)),
        ("test", t => TestAsync(t, version)),
    ];

    public async Task<uint> VersionAsync(string token)
    {
        ApiResult view = await GetAsync(token);
        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        return view.Json.GetProperty("setup").GetProperty("version").GetUInt32();
    }

    /// <summary>Saves through the API; fails the test if refused. Answers the new version.</summary>
    public async Task<uint> SavedAsync(string token, string apiKey = KeyA)
    {
        ApiResult saved = await SaveAsync(token, apiKey);
        saved.Status.ShouldBe(HttpStatusCode.OK, saved.Body);
        return saved.Json.GetProperty("setup").GetProperty("version").GetUInt32();
    }

    public Task<List<EngineProviderSetup>> SetupsAsync() =>
        TestTenants.QueryAsync(Factory, c => c.EngineProviderSetups.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct));

    public Task<List<(AuditLogEntry Entry, AuditEngineDetail Detail)>> EntriesAsync() =>
        TestTenants.QueryAsync(Factory, async c =>
            (await c.AuditLogEntries.IgnoreQueryFilters().AsNoTracking().OrderBy(e => e.Sequence)
                .Join(c.AuditEngineDetails.IgnoreQueryFilters().AsNoTracking(), e => e.Id, d => d.AuditEntryId, (e, d) => new { e, d })
                .ToListAsync(Ct))
            .Select(x => (x.e, x.d)).ToList());

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}
