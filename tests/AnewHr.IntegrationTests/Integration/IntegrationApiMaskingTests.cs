using System.Net;
using System.Text.Json;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>
/// Spec 0023, AC-4 (S2, S3): a candidate with a name, e-mail, phone, a CV with a distinctive phrase, a move rationale,
/// an archive note, a human-verdict note, a kit question, a scorecard note and an assessment — the raw answers hold none
/// of them, no engine verdict or "n/m" summary, and no field beyond the listed ones. Strings are compared decoded (Known
/// traps, spec 0010: the serializer's escaping would hide a match) and the phone also as its digits.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IntegrationApiMaskingTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Name = "Ayşe Gizemli-Örnek";
    private const string Email = "ayse.gizemli@example.test";
    private const string Phone = "+90 532 111 2233";
    private const string CvPhrase = "Quasar lighthouse orchestration";
    private const string MoveRationale = "Peculiar rationale about distributed tea kettles.";
    private const string ArchiveNote = "Archive note mentioning velvet submarines.";
    private const string VerdictNote = "Verdict note about cinnamon algorithms.";
    private const string KitQuestion = "Kit question about lunar spreadsheets?";
    private const string KitListenFor = "Listen for marmalade telemetry.";
    private const string ScorecardNote = "Scorecard note about turquoise compilers.";

    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => Strings(p.Value).Append(p.Name)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        JsonValueKind.String => [element.GetString()!],
        _ => [element.GetRawText()],
    };

    [Fact]
    public async Task AC4_seeded_personal_data_and_free_text_never_reach_an_answer()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var cvs = new CvApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid positionId = await pipeline.OpenPositionAsync(sena);
        Guid applicationId = await pipeline.ApplicationAsync(sena, positionId, fullName: Name, email: Email, phone: Phone);
        Guid candidateId = await TestTenants.QueryAsync(install.Factory, c => c.Applications.IgnoreQueryFilters().Where(a => a.Id == applicationId).Select(a => a.CandidateId).SingleAsync(TestContext.Current.CancellationToken));
        await cvs.UploadedAsync(sena, candidateId, SyntheticPdf.Text(["Curriculum vitae", $"{CvPhrase} across twelve teams.", "Experience 2019-2024 Senior engineer."]));
        await pipeline.MovedAsync(sena, applicationId, ApplicationStage.Interview, MoveRationale);
        await pipeline.ArchivedAsync(sena, applicationId, ArchiveReason.OfferDeclined, ArchiveNote);

        // The engine's and the interview's records, stored as their own write paths store them (spec 0016, 0018).
        AnewHr.Domain.Identity.User admin = await TestTenants.QueryAsync(install.Factory, c => c.Users.IgnoreQueryFilters().SingleAsync(u => u.Email == "ada@acme.test", TestContext.Current.CancellationToken));
        DateTimeOffset now = install.Clock.GetUtcNow();
        var draft = Position.Create(Guid.CreateVersion7(), install.AcmeId, 2026, 90, "Criteria holder", "Engineering", null, "Soon.", admin.Id, now);
        draft.AddCriterion(Guid.CreateVersion7(), "Distributed systems", CriterionType.Required, "CV", now);
        var assessment = MatchAssessment.Create(Guid.CreateVersion7(), install.AcmeId, applicationId, Guid.CreateVersion7(), 1, "claude-opus-5-5", "1.0.0/match-1", "en", admin.Id, now);
        Guid criterionId = draft.Criteria.Single().Id;
        assessment.AddRow(criterionId, MatchVerdict.Met, 1, 0);
        var verdict = new HumanVerdict(Guid.CreateVersion7(), install.AcmeId, assessment.Id, criterionId, MatchVerdict.NotMet, admin.Id, now);
        var question = new InterviewKitQuestion(Guid.CreateVersion7(), install.AcmeId, applicationId, criterionId, KitQuestionOrigin.Human, null, KitQuestion, KitListenFor, admin.Id, now);
        var scorecard = new InterviewScorecard(Guid.CreateVersion7(), install.AcmeId, applicationId, admin.Id, DateOnly.FromDateTime(now.UtcDateTime), null, now);
        await Seed(install, draft);
        await Seed(install, assessment);
        await Seed(install, verdict, new HumanVerdictNote(verdict.Id, install.AcmeId, VerdictNote), question, scorecard);
        await Seed(install, new ScorecardFinding(scorecard.Id, install.AcmeId, criterionId, 1, InterviewFinding.Met), new ScorecardNote(scorecard.Id, install.AcmeId, criterionId, ScorecardNote));

        string key = await IntegrationKeySeed.SeedAsync(install.Factory, install.AcmeId, now.AddMinutes(-1));
        HttpClient client = install.Factory.CreateApiClient();
        string businessId = await TestTenants.QueryAsync(install.Factory, c => c.Positions.IgnoreQueryFilters().Where(p => p.Id == positionId).Select(p => p.BusinessId).SingleAsync(TestContext.Current.CancellationToken));
        RawAnswer positions = await IntegrationInstall.RawAsync(client, "positions", $"Bearer {key}");
        RawAnswer applications = await IntegrationInstall.RawAsync(client, $"positions/{businessId}/applications", $"Bearer {key}");

        positions.Status.ShouldBe(HttpStatusCode.OK, positions.Body);
        applications.Status.ShouldBe(HttpStatusCode.OK, applications.Body);
        JsonElement item = applications.Json.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        item.EnumerateObject().Select(p => p.Name).ShouldBe(["candidateBusinessId", "stage", "status", "archiveReason", "appliedOn", "inStageSince", "archivedOn"]);
        (item.GetProperty("stage").GetString(), item.GetProperty("status").GetString(), item.GetProperty("archiveReason").GetString()).ShouldBe(("Interview", "Archived", "OfferDeclined"));
        foreach (RawAnswer answer in new[] { positions, applications })
        {
            answer.Header("Cache-Control").ShouldBe("no-store");
            string[] strings = [.. Strings(answer.Json)];
            foreach (string seeded in new[] { Name, "Ayşe", "Gizemli", Email, "gizemli", Phone, "5321112233", CvPhrase, "Quasar", MoveRationale, ArchiveNote, VerdictNote, KitQuestion, KitListenFor, ScorecardNote, "Criteria holder", "Distributed systems", "We are hiring" })
            {
                strings.ShouldNotContain(s => s.Contains(seeded, StringComparison.OrdinalIgnoreCase), seeded);
                answer.Body.ShouldNotContain(seeded, Case.Insensitive);
            }

            strings.ShouldNotContain(s => s.Contains("Met", StringComparison.Ordinal) || s.Contains("Uncertain", StringComparison.Ordinal) || s.Contains("verdict", StringComparison.OrdinalIgnoreCase), "no engine verdict");
            strings.ShouldNotContain(s => System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d+\s*/\s*\d+$"), "no n/m summary");
        }
    }

    private static async Task Seed(PositionInstall install, params object[] entities)
    {
        using Microsoft.Extensions.DependencyInjection.IServiceScope scope = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateScope(install.Factory.Services);
        AnewHr.Persistence.Contexts.AnewHrDbContext context = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<AnewHr.Persistence.Contexts.AnewHrDbContext>(scope.ServiceProvider);
        context.AddRange(entities);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
