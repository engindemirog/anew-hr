using System.Net;
using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// An installation for the posting-to-criteria converter (spec 0014): Acme's Administrator Ada with the engine set up,
/// an HR Specialist, an HR Manager, a Hiring Manager and an Employee; Globex with an HR Specialist and its own engine.
/// The provider is <see cref="FakeProviderAdapter"/>, whose network is the host's <see cref="RefusingProviderHandler"/>:
/// no test reaches a real provider. Postings are synthetic.
/// </summary>
public sealed class SuggestionInstall : IAsyncDisposable
{
    /// <summary>A synthetic posting: every passage the answers below quote is in it, verbatim.</summary>
    public const string Posting =
        "Backend Developer\n\nWe are looking for a backend developer.\n\nAt least five years of professional backend development in C# and .NET.\n" +
        "Solid experience with PostgreSQL in production.\nFluent written and spoken English.\nExperience with React is a plus.";

    private SuggestionInstall(string connectionString, AnewHrApiFactory factory, FakeTimeProvider clock, FakeProviderAdapter provider)
    {
        ConnectionString = connectionString;
        Factory = factory;
        Clock = clock;
        Provider = provider;
        Auth = new AuthApi(factory.CreateApiClient());
        Positions = new PositionApi(Auth);
    }

    public string ConnectionString { get; }

    public AnewHrApiFactory Factory { get; }

    public FakeTimeProvider Clock { get; }

    public FakeProviderAdapter Provider { get; }

    public AuthApi Auth { get; }

    public PositionApi Positions { get; }

    public Guid AcmeId { get; private set; }

    public Tenant Globex { get; private set; } = null!;

    public User Specialist { get; private set; } = null!;

    public User Hilal { get; private set; } = null!;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The usual answer: three suggestions, each resting on a passage of <see cref="Posting"/>.</summary>
    public static string Typical => Answer(
        ("5+ years of backend development in C# and .NET", "required", "CV: work history with dates.", "At least five years of professional backend development in C# and .NET."),
        ("Fluent English", "required", "Interview held partly in English.", "Fluent written and spoken English."),
        ("React experience", "preferred", "Portfolio with a React project.", "Experience with React is a plus."));

    public static string Answer(params (string Text, string Type, string Note, string Passage)[] suggestions) =>
        JsonSerializer.Serialize(new { suggestions = suggestions.Select(s => new { text = s.Text, type = s.Type, verifiabilityNote = s.Note, postingPassage = s.Passage }) });

    public static async Task<SuggestionInstall> CreateAsync(string connectionString, ILoggerProvider? logs = null, bool configured = true)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
        var provider = new FakeProviderAdapter();
        var factory = new AnewHrApiFactory(connectionString, migrate: true, timeProvider: clock, logs: logs, replaceServices: services =>
        {
            services.RemoveAll<IEngineProviderAdapter>();
            services.AddSingleton<IEngineProviderAdapter>(provider);
        });
        var install = new SuggestionInstall(connectionString, factory, clock, provider);
        ((int)(await install.Auth.SetupAsync()).Status).ShouldBeLessThan(300);
        install.AcmeId = await TestTenants.SetupTenantIdAsync(factory);
        install.Specialist = await TestTenants.AddUserAsync(factory, install.AcmeId, "Sena Specialist", "sena@acme.test", Role.HrSpecialist);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Mert Manager", "mert@acme.test", Role.HrManager);
        install.Hilal = await TestTenants.AddUserAsync(factory, install.AcmeId, "Hilal Hiring", "hilal@acme.test", Role.HiringManager);
        await TestTenants.AddUserAsync(factory, install.AcmeId, "Emre Employee", "emre@acme.test", Role.Employee);
        install.Globex = await TestTenants.AddTenantAsync(factory, "Globex");
        await TestTenants.AddUserAsync(factory, install.Globex.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        await TestTenants.AddUserAsync(factory, install.Globex.Id, "Gizem Globex", "gizem@globex.test", Role.HrSpecialist);
        if (configured)
        {
            await install.ConfigureAsync(await install.TokenAsync("ada@acme.test"), EngineInstall.KeyA);
        }

        return install;
    }

    /// <summary>Sets the organization's engine up through spec 0013's API, as its Administrator would.</summary>
    public async Task ConfigureAsync(string adminToken, string apiKey)
    {
        ApiResult saved = await Auth.SendAsync(HttpMethod.Put, EngineInstall.Url, new { provider = "Anthropic", model = "claude-opus-5-5", apiKey }, adminToken);
        saved.Status.ShouldBe(HttpStatusCode.OK, saved.Body);
    }

    public async Task<string> TokenAsync(string email)
    {
        ApiResult signedIn = await Auth.SignInFullyAsync(email, Clock);
        signedIn.Status.ShouldBe(HttpStatusCode.OK, signedIn.Body);
        return signedIn.AccessToken;
    }

    public static string SuggestionsUrl(Guid positionId) => $"{PositionApi.Url}/{positionId}/criteria-suggestions";

    public Task<ApiResult> GetAsync(string? token, Guid positionId) => Auth.SendAsync(HttpMethod.Get, SuggestionsUrl(positionId), accessToken: token);

    public Task<ApiResult> SuggestAsync(string? token, Guid positionId, CancellationToken? cancellationToken = null) =>
        Auth.SendAsync(HttpMethod.Post, SuggestionsUrl(positionId), new { }, token, cancellationToken: cancellationToken);

    public Task<ApiResult> AcceptAsync(string? token, Guid positionId, Guid suggestionId, uint version, string? text = null, string? type = null, string? note = null) =>
        Auth.SendAsync(HttpMethod.Post, $"{SuggestionsUrl(positionId)}/{suggestionId}/accept", text is null && type is null && note is null ? new { version } : new { version, text, type, note }, token);

    public Task<ApiResult> DismissAsync(string? token, Guid positionId, Guid suggestionId) =>
        Auth.SendAsync(HttpMethod.Post, $"{SuggestionsUrl(positionId)}/{suggestionId}/dismiss", new { }, token);

    /// <summary>A draft with the synthetic posting, made by the given HR person; answers its id.</summary>
    public Task<Guid> DraftAsync(string hrToken, string posting = Posting, Guid? hiringManagerId = null) =>
        Positions.CreatedAsync(hrToken, hiringManagerId, posting);

    /// <summary>Asks for suggestions and answers the ids of those to review, in order; fails the test if refused.</summary>
    public async Task<Guid[]> SuggestedAsync(string hrToken, Guid positionId, string answer)
    {
        Provider.Script.Enqueue(answer);
        ApiResult asked = await SuggestAsync(hrToken, positionId);
        asked.Status.ShouldBe(HttpStatusCode.OK, asked.Body);
        return PendingIds(asked);
    }

    public static JsonElement[] Pending(ApiResult view) =>
        [.. view.Json.GetProperty("latest").GetProperty("pending").EnumerateArray()];

    public static Guid[] PendingIds(ApiResult view) => [.. Pending(view).Select(s => s.GetProperty("id").GetGuid())];

    public static string[] PendingTexts(ApiResult view) => [.. Pending(view).Select(s => s.GetProperty("text").GetString()!)];

    public Task<List<CriteriaSuggestionRun>> RunsAsync() =>
        TestTenants.QueryAsync(Factory, c => c.CriteriaSuggestionRuns.IgnoreQueryFilters().AsNoTracking().Include(r => r.Suggestions).OrderBy(r => r.Sequence).ToListAsync(Ct));

    public Task<List<SuggestionDecision>> DecisionsAsync() =>
        TestTenants.QueryAsync(Factory, c => c.SuggestionDecisions.IgnoreQueryFilters().AsNoTracking().OrderBy(d => d.DecidedAt).ToListAsync(Ct));

    public Task<List<Criterion>> StoredCriteriaAsync(Guid positionId) =>
        TestTenants.QueryAsync(Factory, c => c.Criteria.IgnoreQueryFilters().AsNoTracking().Where(x => x.PositionId == positionId).OrderBy(x => x.SortOrder).ToListAsync(Ct));

    public Task<List<CriterionChangeRecord>> CriterionRecordsAsync(Guid positionId) =>
        TestTenants.QueryAsync(Factory, c => c.CriterionChangeRecords.IgnoreQueryFilters().AsNoTracking().Where(r => r.PositionId == positionId).ToListAsync(Ct));

    /// <summary>The engine calls recorded in the audit log (spec 0013's details), oldest first.</summary>
    public Task<List<AuditEngineDetail>> EngineCallsAsync() =>
        TestTenants.QueryAsync(Factory, async c =>
            await c.AuditLogEntries.IgnoreQueryFilters().AsNoTracking().Where(e => e.Action == AuditAction.EngineCalled).OrderBy(e => e.Sequence)
                .Join(c.AuditEngineDetails.IgnoreQueryFilters().AsNoTracking(), e => e.Id, d => d.AuditEntryId, (e, d) => d)
                .ToListAsync(Ct));

    public Task<int> AsOwnerAsync(string sql) => TestIdentities.ExecuteAsync(TestIdentities.OwnerOf(ConnectionString), sql);

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}
