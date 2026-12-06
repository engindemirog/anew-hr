using System.Net;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>Calls the positions API (spec 0008) as the web app does.</summary>
public sealed class PositionApi(AuthApi api)
{
    public const string Url = "/api/v1/positions";

    public Task<ApiResult> ListAsync(string? accessToken) => api.SendAsync(HttpMethod.Get, Url, accessToken: accessToken);

    public Task<ApiResult> GetAsync(string? accessToken, Guid id) => api.SendAsync(HttpMethod.Get, $"{Url}/{id}", accessToken: accessToken);

    public Task<ApiResult> HiringManagersAsync(string? accessToken) => api.SendAsync(HttpMethod.Get, $"{Url}/hiring-managers", accessToken: accessToken);

    public Task<ApiResult> CreateAsync(string? accessToken, string? title = "Backend Developer", string? unit = "Engineering", Guid? hiringManagerId = null, string? postingText = "We are hiring.") =>
        api.SendAsync(HttpMethod.Post, Url, new { title, unit, hiringManagerId, postingText }, accessToken);

    public Task<ApiResult> EditAsync(string? accessToken, Guid id, uint version, string? title = "Data Engineer", string? unit = "Data", Guid? hiringManagerId = null, string? postingText = "New text") =>
        api.SendAsync(HttpMethod.Put, $"{Url}/{id}", new { title, unit, hiringManagerId, postingText, version }, accessToken);

    public Task<ApiResult> ChangeStatusAsync(string? accessToken, Guid id, string change, uint version) =>
        api.SendAsync(HttpMethod.Post, $"{Url}/{id}/{change}", new { version }, accessToken);

    // Spec 0009: criteria, under their position; every change carries the position's version.
    public Task<ApiResult> AddCriterionAsync(string? accessToken, Guid id, uint version, string? text = "5+ years of backend", string? type = "Required", string? note = "CV, experience section") =>
        api.SendAsync(HttpMethod.Post, $"{Url}/{id}/criteria", new { text, type, note, version }, accessToken);

    public Task<ApiResult> EditCriterionAsync(string? accessToken, Guid id, Guid criterionId, uint version, string? text = "Edited", string? type = "Preferred", string? note = "Interview") =>
        api.SendAsync(HttpMethod.Put, $"{Url}/{id}/criteria/{criterionId}", new { text, type, note, version }, accessToken);

    public Task<ApiResult> MoveCriterionAsync(string? accessToken, Guid id, Guid criterionId, string direction, uint version) =>
        api.SendAsync(HttpMethod.Post, $"{Url}/{id}/criteria/{criterionId}/move", new { direction, version }, accessToken);

    public Task<ApiResult> RemoveCriterionAsync(string? accessToken, Guid id, Guid criterionId, uint version) =>
        api.SendAsync(HttpMethod.Post, $"{Url}/{id}/criteria/{criterionId}/remove", new { version }, accessToken);

    /// <summary>Adds criteria through the API, as HR would, and answers their ids in order.</summary>
    public async Task<Guid[]> WithCriteriaAsync(string accessToken, Guid id, params string[] texts)
    {
        foreach (string text in texts)
        {
            ApiResult added = await AddCriterionAsync(accessToken, id, await VersionAsync(accessToken, id), text);
            added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        }

        return await CriterionIdsAsync(accessToken, id);
    }

    public async Task<Guid[]> CriterionIdsAsync(string accessToken, Guid id) =>
        [.. (await GetAsync(accessToken, id)).Json.GetProperty("criteria").EnumerateArray().Select(c => c.GetProperty("id").GetGuid())];

    public async Task<string[]> CriterionTextsAsync(string accessToken, Guid id) =>
        [.. (await GetAsync(accessToken, id)).Json.GetProperty("criteria").EnumerateArray().Select(c => c.GetProperty("text").GetString()!)];

    /// <summary>Creates a position and answers its id; fails the test if creation is refused.</summary>
    public async Task<Guid> CreatedAsync(string accessToken, Guid? hiringManagerId = null, string postingText = "We are hiring.", string title = "Backend Developer")
    {
        ApiResult created = await CreateAsync(accessToken, title: title, hiringManagerId: hiringManagerId, postingText: postingText);
        created.Status.ShouldBe(HttpStatusCode.Created, created.Body);
        return created.Json.GetProperty("id").GetGuid();
    }

    public async Task<uint> VersionAsync(string accessToken, Guid id)
    {
        ApiResult details = await GetAsync(accessToken, id);
        details.Status.ShouldBe(HttpStatusCode.OK, details.Body);
        return details.Json.GetProperty("version").GetUInt32();
    }

    /// <summary>Moves a position to the given status through the API, as HR would.</summary>
    public async Task<Guid> InStatusAsync(string accessToken, PositionStatus status, Guid? hiringManagerId = null)
    {
        Guid id = await CreatedAsync(accessToken, hiringManagerId);
        if (status is PositionStatus.Open or PositionStatus.Closed)
        {
            (await ChangeStatusAsync(accessToken, id, status == PositionStatus.Open ? "open" : "close", await VersionAsync(accessToken, id))).Status.ShouldBe(HttpStatusCode.OK);
        }

        return id;
    }
}

/// <summary>
/// An installation for the spec 0008 endpoints: Acme with its Administrator (setup), an HR Specialist, an HR
/// Manager, two Hiring Managers and an Employee; Globex with an HR Specialist and a Hiring Manager of its own.
/// The host runs on a fixed clock that never moves by itself, so a business id's year never depends on the
/// wall clock (review round 1, L-1: a run crossing New Year UTC).
/// </summary>
public sealed class PositionInstall : IAsyncDisposable
{
    /// <summary>The installation's clock starts here: a fixed instant, not the wall clock.</summary>
    public static readonly DateTimeOffset Start = new(2026, 6, 15, 9, 0, 0, TimeSpan.Zero);

    private PositionInstall(AnewHrApiFactory factory, AuthApi auth, FakeTimeProvider clock)
    {
        Factory = factory;
        Auth = auth;
        Clock = clock;
        Positions = new PositionApi(auth);
    }

    public AnewHrApiFactory Factory { get; }

    public AuthApi Auth { get; }

    public PositionApi Positions { get; }

    public FakeTimeProvider Clock { get; }

    /// <summary>The UTC year a position created now is numbered in (spec 0008, AC-1).</summary>
    public int Year => Clock.GetUtcNow().UtcDateTime.Year;

    public Guid AcmeId { get; private set; }

    public Tenant Globex { get; private set; } = null!;

    public User Specialist { get; private set; } = null!;

    public User Manager { get; private set; } = null!;

    public User Hilal { get; private set; } = null!;

    public User Oya { get; private set; } = null!;

    public User Employee { get; private set; } = null!;

    public User GlobexSpecialist { get; private set; } = null!;

    public User GlobexHiringManager { get; private set; } = null!;

    /// <param name="configure">Applied to the factory before its first client (spec 0015, fix round 1: <c>UseKestrel</c>).</param>
    /// <param name="replaceServices">Spec 0016: services replaced in the host (the fake engine provider).</param>
    public static async Task<PositionInstall> CreateAsync(
        string connectionString, Microsoft.Extensions.Logging.ILoggerProvider? logs = null, Action<AnewHrApiFactory>? configure = null, Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? replaceServices = null)
    {
        var clock = new FakeTimeProvider(Start);
        var factory = new AnewHrApiFactory(connectionString, migrate: true, timeProvider: clock, logs: logs, replaceServices: replaceServices);
        configure?.Invoke(factory);
        var install = new PositionInstall(factory, new AuthApi(factory.CreateApiClient()), clock);
        await install.Auth.SetupAsync();
        install.AcmeId = await TestTenants.SetupTenantIdAsync(factory);
        install.Specialist = await TestTenants.AddUserAsync(factory, install.AcmeId, "Sena Specialist", "sena@acme.test", Role.HrSpecialist);
        install.Manager = await TestTenants.AddUserAsync(factory, install.AcmeId, "Mert Manager", "mert@acme.test", Role.HrManager);
        install.Hilal = await TestTenants.AddUserAsync(factory, install.AcmeId, "Hilal Hiring", "hilal@acme.test", Role.HiringManager);
        install.Oya = await TestTenants.AddUserAsync(factory, install.AcmeId, "Oya Other", "oya@acme.test", Role.HiringManager);
        install.Employee = await TestTenants.AddUserAsync(factory, install.AcmeId, "Emre Employee", "emre@acme.test", Role.Employee);
        install.Globex = await TestTenants.AddTenantAsync(factory, "Globex");
        install.GlobexSpecialist = await TestTenants.AddUserAsync(factory, install.Globex.Id, "Gizem Globex", "gizem@globex.test", Role.HrSpecialist);
        install.GlobexHiringManager = await TestTenants.AddUserAsync(factory, install.Globex.Id, "Gani Globex", "gani@globex.test", Role.HiringManager);
        return install;
    }

    /// <summary>A fresh access token of a fully signed-in session (the second step done where it is due).</summary>
    public async Task<string> TokenAsync(string email)
    {
        ApiResult signedIn = await Auth.SignInFullyAsync(email, Clock);
        signedIn.Status.ShouldBe(HttpStatusCode.OK, signedIn.Body);
        return signedIn.AccessToken;
    }

    public Task<int> RecordsAsync(Guid? positionId = null) =>
        TestTenants.QueryAsync(Factory, c => c.PositionChangeRecords.IgnoreQueryFilters().CountAsync(r => positionId == null || r.PositionId == positionId, TestContext.Current.CancellationToken));

    public Task<List<PositionChangeRecord>> RecordsOfAsync(Guid positionId) =>
        TestTenants.QueryAsync(Factory, c => c.PositionChangeRecords.IgnoreQueryFilters().AsNoTracking().Where(r => r.PositionId == positionId).OrderBy(r => r.At).ThenBy(r => r.Kind).ToListAsync(TestContext.Current.CancellationToken));

    /// <summary>Spec 0009: the criteria change records, of one position or of all.</summary>
    public Task<List<CriterionChangeRecord>> CriterionRecordsAsync(Guid? positionId = null) =>
        TestTenants.QueryAsync(Factory, c => c.CriterionChangeRecords.IgnoreQueryFilters().AsNoTracking().Where(r => positionId == null || r.PositionId == positionId).OrderBy(r => r.At).ThenBy(r => r.Id).ToListAsync(TestContext.Current.CancellationToken));

    /// <summary>Spec 0009: every stored criterion of a position, removed ones included.</summary>
    public Task<List<Criterion>> StoredCriteriaAsync(Guid positionId) =>
        TestTenants.QueryAsync(Factory, c => c.Criteria.IgnoreQueryFilters().AsNoTracking().Where(x => x.PositionId == positionId).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(TestContext.Current.CancellationToken));

    public Task<Position> StoredAsync(Guid positionId) =>
        TestTenants.QueryAsync(Factory, c => c.Positions.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == positionId, TestContext.Current.CancellationToken));

    public Task<int> PositionCountAsync() =>
        TestTenants.QueryAsync(Factory, c => c.Positions.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}
