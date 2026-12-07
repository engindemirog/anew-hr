using System.Net;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>One raw answer of the API: status, every header (response and content) and the body as sent.</summary>
public sealed record RawAnswer(HttpStatusCode Status, IReadOnlyDictionary<string, string> Headers, string Body)
{
    public System.Text.Json.JsonElement Json => System.Text.Json.JsonDocument.Parse(Body).RootElement;

    public string? Header(string name) => Headers.TryGetValue(name, out string? value) ? value : null;
}

/// <summary>
/// An installation for spec 0023: Acme's Administrators Ada and Ali and one person of every other role, Globex with its
/// own Administrator Gul; the clock is the test's. Keys are created through the API with a fresh step-up code; positions,
/// candidates and applications are seeded through the product's context (synthetic data only).
/// </summary>
public sealed class IntegrationInstall : IAsyncDisposable
{
    public const string KeysUrl = "/api/v1/integration-keys";
    public const string ApiUrl = "/api/integration/v1";

    public static readonly DateTimeOffset Start = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly HttpClient _client;

    private IntegrationInstall(string connectionString, AnewHrApiFactory factory, FakeTimeProvider clock)
    {
        ConnectionString = connectionString;
        Factory = factory;
        Clock = clock;
        _client = factory.CreateApiClient();
        Auth = new AuthApi(_client);
    }

    public string ConnectionString { get; }

    public AnewHrApiFactory Factory { get; }

    public FakeTimeProvider Clock { get; }

    public AuthApi Auth { get; }

    public Guid AcmeId { get; private set; }

    public User Ada { get; private set; } = null!;

    public Tenant Globex { get; private set; } = null!;

    public User Gul { get; private set; } = null!;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static readonly string[] OtherRoles = ["sena@acme.test", "mert@acme.test", "hilal@acme.test", "emre@acme.test"];

    /// <param name="replaceServices">Spec 0024: services replaced in the host (the webhook connector and trust).</param>
    public static async Task<IntegrationInstall> CreateAsync(string connectionString, ILoggerProvider? logs = null, Action<IServiceCollection>? replaceServices = null)
    {
        var clock = new FakeTimeProvider(Start);
        var factory = new AnewHrApiFactory(connectionString, migrate: true, timeProvider: clock, logs: logs, replaceServices: replaceServices);
        var install = new IntegrationInstall(connectionString, factory, clock);
        ApiResult setup = await install.Auth.SetupAsync();
        ((int)setup.Status).ShouldBeLessThan(300, setup.Body);
        install.AcmeId = await TestTenants.SetupTenantIdAsync(factory);
        install.Ada = await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(u => u.Email == "ada@acme.test", Ct));
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Ali Admin", "ali@acme.test", Role.Admin);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Sena Specialist", "sena@acme.test", Role.HrSpecialist);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Mert Manager", "mert@acme.test", Role.HrManager);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Hilal Hiring", "hilal@acme.test", Role.HiringManager);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Emre Employee", "emre@acme.test", Role.Employee);
        install.Globex = await TestTenants.AddTenantAsync(factory, "Globex");
        install.Gul = await TestTenants.AddUserAsync(factory, install.Globex.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        return install;
    }

    private readonly Dictionary<string, (string Token, DateTimeOffset At)> _tokens = [];

    /// <summary>A completed session's access token for the login, signed in again once the clock moved 5 minutes past it.</summary>
    public async Task<string> TokenAsync(string email = "ada@acme.test")
    {
        if (!_tokens.TryGetValue(email, out (string Token, DateTimeOffset At) held) || Clock.GetUtcNow() - held.At > TimeSpan.FromMinutes(5))
        {
            ApiResult signedIn = await Auth.SignInFullyAsync(email, Clock);
            signedIn.Status.ShouldBe(HttpStatusCode.OK, signedIn.Body);
            held = _tokens[email] = (signedIn.AccessToken, Clock.GetUtcNow());
        }

        return held.Token;
    }

    /// <summary>The next unused authenticator code of the login; moves the clock 30 s when the window's codes are used.</summary>
    public string Code(string email = "ada@acme.test")
    {
        try
        {
            return Auth.NextCode(email, Clock);
        }
        catch (InvalidOperationException)
        {
            Clock.Advance(TimeSpan.FromSeconds(30));
            return Auth.NextCode(email, Clock);
        }
    }

    public async Task<ApiResult> CreateAsync(string? token, string? name = "Reporting warehouse", string[]? permissions = null, int? days = 90, string? code = null, string email = "ada@acme.test") =>
        await Auth.SendAsync(HttpMethod.Post, KeysUrl, new { name, permissions = permissions ?? ["ReadPositions", "ReadApplications"], expiresInDays = days, code = code ?? Code(email) }, token);

    /// <summary>Creates a key as Ada (or <paramref name="email"/>); fails the test if refused. Answers the id and the key text.</summary>
    public async Task<(Guid Id, string Key)> KeyAsync(string name = "Reporting warehouse", string[]? permissions = null, int days = 90, string email = "ada@acme.test")
    {
        ApiResult created = await CreateAsync(await TokenAsync(email), name, permissions, days, email: email);
        created.Status.ShouldBe(HttpStatusCode.OK, created.Body);
        return (created.Json.GetProperty("id").GetGuid(), created.Json.GetProperty("key").GetString()!);
    }

    public Task<ApiResult> ListAsync(string? token) => Auth.SendAsync(HttpMethod.Get, KeysUrl, accessToken: token);

    public Task<ApiResult> RevokeAsync(string? token, Guid id) => Auth.SendAsync(HttpMethod.Post, $"{KeysUrl}/{id}/revoke", accessToken: token);

    /// <summary>A call of the integration API, its authorization header set as given (or none), the answer whole.</summary>
    public Task<RawAnswer> CallAsync(string path, string? authorization, IReadOnlyDictionary<string, string>? headers = null) => RawAsync(_client, path, authorization, headers);

    /// <summary>A GET of the integration API (a relative path is under <see cref="ApiUrl"/>) on any client, answered whole.</summary>
    public static async Task<RawAnswer> RawAsync(HttpClient client, string path, string? authorization, IReadOnlyDictionary<string, string>? headers = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path.StartsWith('/') ? path : $"{ApiUrl}/{path}");
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        foreach ((string name, string value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        using HttpResponseMessage response = await client.SendAsync(request, Ct);
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IEnumerable<string>> header in response.Headers.Concat(response.Content.Headers))
        {
            all[header.Key] = string.Join(", ", header.Value);
        }

        return new RawAnswer(response.StatusCode, all, await response.Content.ReadAsStringAsync(Ct));
    }

    public Task<RawAnswer> KeyCallAsync(string path, string key, IReadOnlyDictionary<string, string>? headers = null) => CallAsync(path, $"Bearer {key}", headers);

    // Seeding: straight through the product's context (no API makes 120 positions quickly), synthetic data only.

    public async Task SeedAsync(params object[] entities)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        context.AddRange(entities);
        await context.SaveChangesAsync(Ct);
    }

    private readonly Dictionary<Guid, int> _positionNumbers = [];
    private readonly Dictionary<Guid, int> _candidateNumbers = [];

    /// <summary>A position of the organization (Acme by default) in the given status; its number is the next of its year.</summary>
    public Position NewPosition(PositionStatus status, Guid? tenantId = null, string? title = null, int year = 2026)
    {
        Guid tenant = tenantId ?? AcmeId;
        int number = _positionNumbers[tenant] = _positionNumbers.GetValueOrDefault(tenant) + 1;
        Guid creator = tenant == AcmeId ? Ada.Id : Gul.Id;
        var position = Position.Create(Guid.CreateVersion7(), tenant, year, number, title ?? $"Position {number}", "Engineering", null, "We are hiring.", creator, Clock.GetUtcNow());
        if (status != PositionStatus.Draft)
        {
            position.Open(Clock.GetUtcNow());
        }

        if (status == PositionStatus.Closed)
        {
            position.Close(Clock.GetUtcNow().AddDays(1));
        }

        return position;
    }

    /// <summary>A candidate of the organization with a retention end; the name and contact data are synthetic.</summary>
    public Candidate NewCandidate(DateOnly? retentionEndsOn = null, Guid? tenantId = null, string? fullName = null, string? email = null, string? phone = null)
    {
        Guid tenant = tenantId ?? AcmeId;
        int number = _candidateNumbers[tenant] = _candidateNumbers.GetValueOrDefault(tenant) + 1;
        DateOnly today = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);
        return Candidate.Create(
            Guid.CreateVersion7(), tenant, number, fullName ?? $"Candidate {number}", email ?? $"c{number}@example.test", phone, CandidateSource.Email,
            ConsentStatus.Given, today, retentionEndsOn ?? today.AddYears(1), tenant == AcmeId ? Ada.Id : Gul.Id, Clock.GetUtcNow());
    }

    public JobApplication NewApplication(Candidate candidate, Position position, DateTimeOffset? appliedAt = null) =>
        JobApplication.Create(Guid.CreateVersion7(), position.TenantId, candidate.Id, position.Id, position.CreatedByUserId, appliedAt ?? Clock.GetUtcNow());

    public Task<List<IntegrationKeyChangeRecord>> ChangeRecordsAsync() =>
        TestTenants.QueryAsync(Factory, c => c.IntegrationKeyChangeRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.At).ThenBy(r => r.Id).ToListAsync(Ct));

    public Task<List<IntegrationCallRecord>> CallRecordsAsync() =>
        TestTenants.QueryAsync(Factory, c => c.IntegrationCallRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.At).ThenBy(r => r.Id).ToListAsync(Ct));

    public Task<List<IntegrationKey>> KeysAsync() =>
        TestTenants.QueryAsync(Factory, c => c.IntegrationKeys.IgnoreQueryFilters().AsNoTracking().OrderBy(k => k.CreatedAt).ToListAsync(Ct));

    public Task<int> AsOwnerAsync(string sql) => TestIdentities.ExecuteAsync(TestIdentities.OwnerOf(ConnectionString), sql);

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}

/// <summary>Spec 0023: a key stored straight in the database for an organization (its first Administrator as creator); answers the key text.</summary>
public static class IntegrationKeySeed
{
    public static async Task<string> SeedAsync(AnewHrApiFactory factory, Guid tenantId, DateTimeOffset now, bool positions = true, bool applications = true, int days = 90)
    {
        AnewHr.Application.Common.Security.IntegrationKeyText text = AnewHr.Application.Common.Security.IntegrationKeyText.Generate();
        using IServiceScope scope = factory.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        Guid creator = await context.Users.IgnoreQueryFilters().Where(u => u.TenantId == tenantId && u.Role == Role.Admin).OrderBy(u => u.CreatedAt).Select(u => u.Id).FirstAsync(TestContext.Current.CancellationToken);
        context.IntegrationKeys.Add(new IntegrationKey(
            Guid.CreateVersion7(), tenantId, text.PublicId, System.Security.Cryptography.SHA256.HashData(text.Secret), $"Seeded {text.PublicId}", positions, applications, creator, now, now.AddDays(days)));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return text.Reveal();
    }
}
