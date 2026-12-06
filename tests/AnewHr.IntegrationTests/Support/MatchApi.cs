using System.Net;
using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Audit;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// An installation for the match matrix (spec 0016): spec 0008's people (Sena, Mert, Hilal, Oya, Emre; Globex's Gizem),
/// Acme's engine set up through spec 0013's API, and the fake provider (<see cref="FakeProviderAdapter"/>): no test
/// reaches a real provider. Every CV and every answer is synthetic.
/// </summary>
public sealed class MatchInstall : IAsyncDisposable
{
    /// <summary>The three criteria of <see cref="ReadyAsync"/>, in order.</summary>
    public static readonly string[] Criteria = ["Streaming data pipelines", "10+ years of data engineering", "Python"];

    /// <summary>A passage of the English synthetic CV's masked text, verbatim.</summary>
    public const string PipelinePassage = "Built a streaming pipeline in Kafka and Spark that cut report latency by 40%.";

    public const string SkillsPassage = "Python, SQL, ASP.NET, Airflow";

    public const string HistoryPassage = "Northwind Analytics Ltd. – Data Engineer (2019 – 2024)";

    private MatchInstall(PositionInstall positions, FakeProviderAdapter provider, CapturingLoggerProvider logs, string connectionString)
    {
        Positions = positions;
        Provider = provider;
        Logs = logs;
        ConnectionString = connectionString;
        Pipeline = new PipelineApi(positions);
        Cvs = new CvApi(positions);
    }

    public PositionInstall Positions { get; }

    public FakeProviderAdapter Provider { get; }

    public CapturingLoggerProvider Logs { get; }

    public string ConnectionString { get; }

    public PipelineApi Pipeline { get; }

    public CvApi Cvs { get; }

    public AuthApi Auth => Positions.Auth;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The usual answer for <see cref="Criteria"/>: met, not met and met, each with a passage of the English CV.</summary>
    public static string Typical => Answer(
        (1, "met", "Built a streaming pipeline with Kafka and Spark.", [PipelinePassage]),
        (2, "notMet", "About five years of data engineering are listed.", [HistoryPassage]),
        (3, "met", "Python is listed among the skills.", [SkillsPassage]));

    public static string Answer(params (int Number, string Verdict, string Explanation, string[] Passages)[] rows) =>
        JsonSerializer.Serialize(new { rows = rows.Select(r => new { criterionNumber = r.Number, verdict = r.Verdict, explanation = r.Explanation, passages = r.Passages }) });

    public static async Task<MatchInstall> CreateAsync(string connectionString, bool configured = true)
    {
        var provider = new FakeProviderAdapter();
        var logs = new CapturingLoggerProvider();
        PositionInstall positions = await PositionInstall.CreateAsync(connectionString, logs, replaceServices: services =>
        {
            services.RemoveAll<IEngineProviderAdapter>();
            services.AddSingleton<IEngineProviderAdapter>(provider);
        });
        var install = new MatchInstall(positions, provider, logs, connectionString);
        if (configured)
        {
            ApiResult saved = await install.Auth.SendAsync(
                HttpMethod.Put, EngineInstall.Url, new { provider = "Anthropic", model = "claude-opus-5-5", apiKey = EngineInstall.KeyA }, await install.TokenAsync("ada@acme.test"));
            saved.Status.ShouldBe(HttpStatusCode.OK, saved.Body);
        }

        return install;
    }

    public Task<string> TokenAsync(string email) => Positions.TokenAsync(email);

    /// <summary>
    /// An application ready to assess: an Open position with <see cref="Criteria"/> naming Hilal, a synthetic candidate
    /// (Oliver, the English CV) with that CV uploaded. Answers the application, candidate, position and CV ids.
    /// </summary>
    public async Task<Ready> ReadyAsync(string hrToken, Guid? hiringManagerId = null, byte[]? cv = null, string? retentionEndsOn = "next-year", string[]? criteria = null)
    {
        Guid position = await Positions.Positions.InStatusAsync(hrToken, PositionStatus.Draft, hiringManagerId ?? Positions.Hilal.Id);
        Guid[] criterionIds = await Positions.Positions.WithCriteriaAsync(hrToken, position, criteria ?? Criteria);
        ApiResult opened = await Positions.Positions.ChangeStatusAsync(hrToken, position, "open", await Positions.Positions.VersionAsync(hrToken, position));
        opened.Status.ShouldBe(HttpStatusCode.OK, opened.Body);

        Guid application = await Pipeline.ApplicationAsync(
            hrToken, position, fullName: SyntheticCvs.Oliver.FullName, email: SyntheticCvs.Oliver.Email, phone: SyntheticCvs.Oliver.Phone, retentionEndsOn: retentionEndsOn);
        Guid candidate = (await Pipeline.StoredAsync(application)).CandidateId;
        Guid? cvId = cv is { Length: 0 } ? null : await Cvs.UploadedAsync(hrToken, candidate, cv ?? SyntheticCvs.EnglishPdf());
        return new Ready(application, candidate, position, cvId, criterionIds);
    }

    public sealed record Ready(Guid Application, Guid Candidate, Guid Position, Guid? Cv, Guid[] CriterionIds);

    public static string ReadUrl(Guid applicationId) => $"{PipelineApi.Url}/{applicationId}/match-assessment";

    public Task<ApiResult> GetAsync(string? token, Guid applicationId) => Auth.SendAsync(HttpMethod.Get, ReadUrl(applicationId), accessToken: token);

    public Task<ApiResult> AssessAsync(string? token, Guid applicationId, CancellationToken? cancellationToken = null) =>
        Auth.SendAsync(HttpMethod.Post, $"{PipelineApi.Url}/{applicationId}/match-assessments", new { }, token, cancellationToken: cancellationToken);

    public Task<ApiResult> HumanVerdictAsync(string? token, Guid assessmentId, Guid criterionId, string? verdict, string? note) =>
        Auth.SendAsync(HttpMethod.Post, $"/api/v1/match-assessments/{assessmentId}/criteria/{criterionId}/human-verdicts", new { verdict, note }, token);

    /// <summary>Assesses with the given answer; fails the test if refused. Answers the view.</summary>
    public async Task<ApiResult> AssessedAsync(string hrToken, Guid applicationId, string? answer = null)
    {
        Provider.Script.Enqueue(answer ?? Typical);
        ApiResult assessed = await AssessAsync(hrToken, applicationId);
        assessed.Status.ShouldBe(HttpStatusCode.OK, assessed.Body);
        return assessed;
    }

    public static JsonElement Assessment(ApiResult view) => view.Json.GetProperty("assessment");

    public static Guid AssessmentId(ApiResult view) => Assessment(view).GetProperty("id").GetGuid();

    public static JsonElement[] Rows(ApiResult view) => [.. Assessment(view).GetProperty("rows").EnumerateArray()];

    public Task<List<MatchAssessment>> StoredAsync() =>
        TestTenants.QueryAsync(Positions.Factory, c => c.MatchAssessments.IgnoreQueryFilters().AsNoTracking().Include(a => a.Rows).OrderBy(a => a.Sequence).ToListAsync(Ct));

    public Task<List<MatchAssessmentEvidence>> EvidenceAsync() =>
        TestTenants.QueryAsync(Positions.Factory, c => c.MatchAssessmentEvidence.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct));

    public Task<List<HumanVerdict>> HumanVerdictsAsync() =>
        TestTenants.QueryAsync(Positions.Factory, c => c.HumanVerdicts.IgnoreQueryFilters().AsNoTracking().OrderBy(v => v.Sequence).ToListAsync(Ct));

    /// <summary>The engine calls recorded in the audit log (spec 0013's details), oldest first.</summary>
    public Task<List<AuditEngineDetail>> EngineCallsAsync() =>
        TestTenants.QueryAsync(Positions.Factory, async c =>
            await c.AuditLogEntries.IgnoreQueryFilters().AsNoTracking().Where(e => e.Action == AuditAction.EngineCalled).OrderBy(e => e.Sequence)
                .Join(c.AuditEngineDetails.IgnoreQueryFilters().AsNoTracking(), e => e.Id, d => d.AuditEntryId, (e, d) => d)
                .ToListAsync(Ct));

    /// <summary>The data block of the n-th provider call, as JSON.</summary>
    public JsonElement DataSent(int call = 0)
    {
        string user = Provider.MessagesSeen.ElementAt(call)[1].Text;
        string data = user[(user.IndexOf("<data>\n", StringComparison.Ordinal) + 7)..user.LastIndexOf("\n</data>", StringComparison.Ordinal)];
        return JsonDocument.Parse(data).RootElement.Clone();
    }

    public string LogText() => string.Join("\n", Logs.Lines);

    public ValueTask DisposeAsync() => Positions.DisposeAsync();
}
