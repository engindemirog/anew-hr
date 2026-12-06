using System.Net;
using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Audit;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.MatchAssessments;

/// <summary>
/// Spec 0016 through the API on PostgreSQL, the product connected as spec 0012's application identity, with the fake
/// provider (no network): HR assesses an application, the engine reads the masked CV text and the criteria only, every
/// Met / Not met rests on a passage the server finds, refusals reach no engine, human verdicts are recorded beside the
/// engine's, and a failed call keeps the earlier assessment.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MatchAssessmentEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- AC-1 ----

    [Theory]
    [InlineData("sena@acme.test", ApplicationStage.Screening)]
    [InlineData("mert@acme.test", ApplicationStage.Interview)]
    public async Task AC1_HR_assesses_and_reads_the_rows_in_criteria_order_with_passages_model_and_version_and_the_stage_is_unchanged(string email, ApplicationStage stage)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string hr = await install.TokenAsync(email);
        MatchInstall.Ready ready = await install.ReadyAsync(hr);
        if (stage != ApplicationStage.Screening)
        {
            await install.Pipeline.MovedAsync(hr, ready.Application, stage);
        }

        (await install.Pipeline.StoredAsync(ready.Application)).Stage.ShouldBe(stage);
        var before = await install.Pipeline.StateAsync(ready.Application);
        int entriesBefore = (await install.Pipeline.EntriesAsync()).Count;

        ApiResult assessed = await install.AssessedAsync(hr, ready.Application);

        (assessed.CacheControl).ShouldBe("no-store");
        JsonElement assessment = MatchInstall.Assessment(assessed);
        (assessment.GetProperty("model").GetString(), assessment.GetProperty("assessedAt").GetDateTimeOffset(), assessment.GetProperty("evidence").GetString())
            .ShouldBe(("claude-opus-5-5", install.Positions.Clock.GetUtcNow(), "Present"));
        assessment.GetProperty("engineVersion").GetString().ShouldNotBeNull().ShouldEndWith("/match-1");
        assessment.GetProperty("earlierEngineVersion").GetBoolean().ShouldBeFalse();
        assessment.GetProperty("assessedBy").GetString().ShouldBe(email.StartsWith("sena", StringComparison.Ordinal) ? "Sena Specialist" : "Mert Manager");
        JsonElement[] rows = MatchInstall.Rows(assessed);
        rows.Select(r => (r.GetProperty("criterionText").GetString(), r.GetProperty("verdict").GetString(), r.GetProperty("passageNotFound").GetBoolean()))
            .ShouldBe([(MatchInstall.Criteria[0], "Met", false), (MatchInstall.Criteria[1], "NotMet", false), (MatchInstall.Criteria[2], "Met", false)]);
        rows.Select(r => r.GetProperty("criterionId").GetGuid()).ShouldBe(ready.CriterionIds);
        rows[0].GetProperty("passages").EnumerateArray().Select(p => (p.GetProperty("text").GetString(), p.GetProperty("page").GetInt32()))
            .ShouldBe([(MatchInstall.PipelinePassage, 1)]);
        JsonElement summary = assessment.GetProperty("summary");
        (summary.GetProperty("met").GetInt32(), summary.GetProperty("total").GetInt32(), summary.GetProperty("uncertain").GetInt32(), summary.GetProperty("byPerson").GetInt32())
            .ShouldBe((2, 3, 0, 0));

        ApiResult read = await install.GetAsync(hr, ready.Application);
        read.Status.ShouldBe(HttpStatusCode.OK, read.Body);
        read.CacheControl.ShouldBe("no-store");
        MatchInstall.AssessmentId(read).ShouldBe(MatchInstall.AssessmentId(assessed));
        (await install.Pipeline.StateAsync(ready.Application)).ShouldBe(before);
        (await install.Pipeline.EntriesAsync()).Count.ShouldBe(entriesBefore + 1, "one engine entry, no decision");
        (await install.EngineCallsAsync()).Single().ShouldSatisfyAllConditions(
            d => d.Purpose.ShouldBe(EnginePurpose.MatchAssessment),
            d => d.Outcome.ShouldBe(EngineOutcome.Succeeded));
    }

    [Fact]
    public async Task AC1_an_application_nobody_assessed_has_no_assessment()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);

        ApiResult read = await install.GetAsync(sena, ready.Application);

        read.Status.ShouldBe(HttpStatusCode.OK, read.Body);
        read.Json.GetProperty("assessment").ValueKind.ShouldBe(JsonValueKind.Null);
        read.Json.GetProperty("unavailable").ValueKind.ShouldBe(JsonValueKind.Null);
        read.Json.GetProperty("candidateBusinessId").GetString().ShouldNotBeNull().ShouldMatch(@"^A-\d{4}$");
    }

    // ---- AC-2 ----

    [Fact]
    public async Task AC2_a_verdict_whose_passage_is_not_in_the_CV_is_shown_uncertain_and_flagged_and_the_engine_s_verdict_is_kept()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);

        ApiResult assessed = await install.AssessedAsync(sena, ready.Application, MatchInstall.Answer(
            (1, "met", "Streaming work is described.", ["Built a streaming pipeline in Flink that halved latency."]),
            (2, "notMet", "Not mentioned.", []),
            (3, "uncertain", "Only listed, no project.", [])));

        JsonElement[] rows = MatchInstall.Rows(assessed);
        (rows[0].GetProperty("verdict").GetString(), rows[0].GetProperty("passageNotFound").GetBoolean(), rows[0].GetProperty("passages").GetArrayLength())
            .ShouldBe(("Uncertain", true, 0));
        (rows[1].GetProperty("verdict").GetString(), rows[1].GetProperty("passageNotFound").GetBoolean()).ShouldBe(("Uncertain", true));
        (rows[2].GetProperty("verdict").GetString(), rows[2].GetProperty("passageNotFound").GetBoolean()).ShouldBe(("Uncertain", false));
        MatchAssessment stored = (await install.StoredAsync()).Single();
        stored.Rows.Select(r => (r.EngineVerdict, r.ShownVerdict)).ShouldBe(
            [(MatchVerdict.Met, MatchVerdict.Uncertain), (MatchVerdict.NotMet, MatchVerdict.Uncertain), (MatchVerdict.Uncertain, MatchVerdict.Uncertain)]);
        stored.Rows[0].PassagesDropped.ShouldBe(1);
    }

    [Fact]
    public async Task AC2_an_answer_that_does_not_cover_every_criterion_is_asked_again_and_the_third_failure_is_an_invalid_answer()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        string twoRows = MatchInstall.Answer((1, "met", "Described.", [MatchInstall.PipelinePassage]), (2, "notMet", "Not mentioned.", []));
        install.Provider.Script.Enqueue(twoRows);
        install.Provider.Script.Enqueue(MatchInstall.Typical);

        (await install.AssessAsync(sena, ready.Application)).Status.ShouldBe(HttpStatusCode.OK);
        install.Provider.Calls.ShouldBe(2);

        foreach (int _ in Enumerable.Range(0, 3))
        {
            install.Provider.Script.Enqueue(twoRows);
        }

        ApiResult refused = await install.AssessAsync(sena, ready.Application);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.ServiceUnavailable, "engine-unavailable"));
        refused.Json.GetProperty("reason").GetString().ShouldBe("InvalidAnswer");
        (await install.StoredAsync()).Count.ShouldBe(1);
        (await install.EngineCallsAsync()).Select(d => (d.Outcome, d.Attempts)).ShouldBe([(EngineOutcome.Succeeded, 2), (EngineOutcome.InvalidAnswer, 3)]);
    }

    // ---- AC-3 ----

    [Fact]
    public async Task AC3_the_provider_receives_the_masked_pages_the_criteria_and_the_language_and_nothing_that_identifies_anyone()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string mert = await install.TokenAsync("mert@acme.test");
        (await install.Auth.SetMyLanguageAsync(mert, "tr")).Status.ShouldBe(HttpStatusCode.NoContent);
        MatchInstall.Ready ready = await install.ReadyAsync(mert);
        string businessId = (await install.Pipeline.Candidates.StoredAsync(ready.Candidate)).BusinessId;

        await install.AssessedAsync(mert, ready.Application);

        JsonElement data = install.DataSent();
        data.EnumerateObject().Select(p => p.Name).ShouldBe(["cvPages", "criteria", "explanationLanguage"]);
        data.GetProperty("explanationLanguage").GetString().ShouldBe("tr");
        data.GetProperty("cvPages").EnumerateArray().Select(p => p.GetProperty("page").GetInt32()).ShouldBe([1]);
        data.GetProperty("cvPages")[0].GetProperty("text").GetString().ShouldNotBeNull().ShouldContain(MatchInstall.PipelinePassage);
        data.GetProperty("criteria").EnumerateArray().Select(c => (c.GetProperty("number").GetInt32(), c.GetProperty("text").GetString()))
            .ShouldBe([(1, MatchInstall.Criteria[0]), (2, MatchInstall.Criteria[1]), (3, MatchInstall.Criteria[2])]);
        // The data message: the instructions name the protected characteristics to ignore, so they are not searched here.
        string sent = install.Provider.MessagesSeen.Single()[1].Text;
        foreach (string absent in new[]
                 {
                     SyntheticCvs.Oliver.FullName, "Oliver", "Brennan", SyntheticCvs.Oliver.Email, "+44 20 7946", "(212) 555-0147", "1991", "Gender", "Nationality",
                     businessId, ready.Application.ToString(), ready.Candidate.ToString(), ready.Position.ToString(), "Backend Developer", "We are hiring.", "Mert", "Acme",
                 })
        {
            sent.ShouldNotContain(absent, Case.Insensitive);
        }
    }

    // ---- AC-4 ----

    [Theory]
    [InlineData("no-cv", "match.no-cv")]
    [InlineData("scan", "match.no-text")]
    [InlineData("no-criteria", "match.no-criteria")]
    [InlineData("closed", "match.position-not-open")]
    [InlineData("archived", "match.archived")]
    public async Task AC4_a_refused_request_names_its_reason_reaches_no_engine_and_stores_nothing(string state, string code)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(
            sena,
            cv: state switch { "no-cv" => [], "scan" => SyntheticPdf.Build([PdfPage.Scan()]), _ => null },
            criteria: state == "no-criteria" ? [] : null);
        if (state == "closed")
        {
            (await install.Positions.Positions.ChangeStatusAsync(sena, ready.Position, "close", await install.Positions.Positions.VersionAsync(sena, ready.Position)))
                .Status.ShouldBe(HttpStatusCode.OK);
        }
        else if (state == "archived")
        {
            await install.Pipeline.ArchivedAsync(sena, ready.Application);
        }

        ApiResult refused = await install.AssessAsync(sena, ready.Application);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, code));
        install.Provider.Calls.ShouldBe(0);
        (await install.StoredAsync()).ShouldBeEmpty();
        (await install.EngineCallsAsync()).ShouldBeEmpty();
        ApiResult read = await install.GetAsync(sena, ready.Application);
        read.Json.GetProperty("unavailable").GetString().ShouldNotBeNull();
    }

    [Fact]
    public async Task AC4_the_last_retention_day_is_assessed_and_the_day_after_is_refused_and_shows_nothing()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena, retentionEndsOn: CandidateApi.Iso(install.Pipeline.Candidates.Today.AddDays(1)));

        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // the retention ends today: still assessed
        sena = await install.TokenAsync("sena@acme.test");
        await install.AssessedAsync(sena, ready.Application);
        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // it ended yesterday
        sena = await install.TokenAsync("sena@acme.test");

        ApiResult refused = await install.AssessAsync(sena, ready.Application);
        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "match.retention-ended"));
        install.Provider.Calls.ShouldBe(1);
        ApiResult read = await install.GetAsync(sena, ready.Application);
        read.Json.GetProperty("unavailable").GetString().ShouldBe("RetentionEnded");
        MatchInstall.Assessment(read).GetProperty("evidence").GetString().ShouldBe("RetentionEnded");
        MatchInstall.Rows(read).ShouldBeEmpty();
        read.Body.ShouldNotContain(MatchInstall.PipelinePassage);
        ApiResult note = await install.HumanVerdictAsync(sena, MatchInstall.AssessmentId(read), ready.CriterionIds[0], "Met", "Checked by a person.");
        (note.Status, note.Code).ShouldBe((HttpStatusCode.Conflict, "match.retention-ended"));
    }

    // ---- AC-5 ----

    [Theory]
    [InlineData(EngineUnavailableReason.RateLimited)]
    [InlineData(EngineUnavailableReason.KeyRejected)]
    [InlineData(EngineUnavailableReason.Unreachable)]
    [InlineData(EngineUnavailableReason.TimeLimit)]
    public async Task AC5_an_engine_with_no_answer_stores_nothing_keeps_the_earlier_assessment_and_records_the_call(EngineUnavailableReason reason)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid earlier = MatchInstall.AssessmentId(await install.AssessedAsync(sena, ready.Application));
        install.Provider.Script.Enqueue(reason);

        ApiResult failed = await install.AssessAsync(sena, ready.Application);

        (failed.Status, failed.Code, failed.Json.GetProperty("reason").GetString()).ShouldBe((HttpStatusCode.ServiceUnavailable, "engine-unavailable", reason.ToString()));
        (await install.StoredAsync()).Select(a => a.Id).ShouldBe([earlier]);
        MatchInstall.AssessmentId(await install.GetAsync(sena, ready.Application)).ShouldBe(earlier);
        (await install.EngineCallsAsync()).Count.ShouldBe(2);
        (await install.AssessedAsync(sena, ready.Application)).Status.ShouldBe(HttpStatusCode.OK, "the claim was released");
    }

    [Fact]
    public async Task AC5_an_organization_without_an_engine_is_refused_as_not_configured()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation(), configured: false);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);

        ApiResult refused = await install.AssessAsync(sena, ready.Application);

        (refused.Status, refused.Json.GetProperty("reason").GetString()).ShouldBe((HttpStatusCode.ServiceUnavailable, "NotConfigured"));
        install.Provider.Calls.ShouldBe(0);
        (await install.StoredAsync()).ShouldBeEmpty();
    }

    // ---- AC-6 ----

    [Fact]
    public async Task AC6_HR_records_a_human_verdict_beside_the_engine_s_and_the_summary_counts_it()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid assessment = MatchInstall.AssessmentId(await install.AssessedAsync(sena, ready.Application));

        ApiResult recorded = await install.HumanVerdictAsync(mert, assessment, ready.CriterionIds[1], "Met", "  Runs our cluster at the last job, said in the interview.  ");

        recorded.Status.ShouldBe(HttpStatusCode.OK, recorded.Body);
        recorded.CacheControl.ShouldBe("no-store");
        JsonElement row = MatchInstall.Rows(recorded)[1];
        row.GetProperty("verdict").GetString().ShouldBe("NotMet");
        JsonElement human = row.GetProperty("humanVerdict");
        (human.GetProperty("verdict").GetString(), human.GetProperty("note").GetString(), human.GetProperty("actorName").GetString())
            .ShouldBe(("Met", "Runs our cluster at the last job, said in the interview.", "Mert Manager"));
        JsonElement summary = MatchInstall.Assessment(recorded).GetProperty("summary");
        (summary.GetProperty("met").GetInt32(), summary.GetProperty("byPerson").GetInt32()).ShouldBe((3, 1));
        (await install.StoredAsync()).Single().Rows[1].ShouldSatisfyAllConditions(r => r.EngineVerdict.ShouldBe(MatchVerdict.NotMet), r => r.ShownVerdict.ShouldBe(MatchVerdict.NotMet));
        (await install.HumanVerdictsAsync()).Single().Verdict.ShouldBe(MatchVerdict.Met);
    }

    [Theory]
    [InlineData("Met", "Too short", "match.note-length")]
    [InlineData("Met", "   ", "match.note-length")]
    [InlineData(null, "Checked by a person.", "match.verdict-required")]
    [InlineData("Approved", "Checked by a person.", "match.verdict-required")]
    [InlineData("1", "Checked by a person.", "match.verdict-required")]
    public async Task AC6_a_human_verdict_needs_a_verdict_and_a_note_of_10_to_1000_characters(string? verdict, string note, string code)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid assessment = MatchInstall.AssessmentId(await install.AssessedAsync(sena, ready.Application));

        ApiResult refused = await install.HumanVerdictAsync(sena, assessment, ready.CriterionIds[0], verdict, note);

        refused.Status.ShouldBe(HttpStatusCode.BadRequest, refused.Body);
        refused.Body.ShouldContain(code);
        (await install.HumanVerdictsAsync()).ShouldBeEmpty();
        (await install.HumanVerdictAsync(sena, assessment, ready.CriterionIds[0], "Met", new string('n', 10))).Status.ShouldBe(HttpStatusCode.OK);
        (await install.HumanVerdictAsync(sena, assessment, ready.CriterionIds[0], "Met", new string('ğ', 1000))).Status.ShouldBe(HttpStatusCode.OK);
        (await install.HumanVerdictAsync(sena, assessment, ready.CriterionIds[0], "Met", new string('n', 1001))).Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AC6_a_human_verdict_on_an_earlier_assessment_is_changed_meanwhile_and_a_new_assessment_starts_without_human_verdicts()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid first = MatchInstall.AssessmentId(await install.AssessedAsync(sena, ready.Application));
        (await install.HumanVerdictAsync(sena, first, ready.CriterionIds[1], "Met", "Checked by a person.")).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult again = await install.AssessedAsync(sena, ready.Application);
        ApiResult stale = await install.HumanVerdictAsync(sena, first, ready.CriterionIds[0], "NotMet", "Checked by a person.");

        (stale.Status, stale.Code).ShouldBe((HttpStatusCode.Conflict, "match.changed"));
        MatchInstall.Rows(again).ShouldAllBe(r => r.GetProperty("humanVerdict").ValueKind == JsonValueKind.Null);
        MatchInstall.Assessment(again).GetProperty("summary").GetProperty("byPerson").GetInt32().ShouldBe(0);
        (await install.HumanVerdictsAsync()).Count.ShouldBe(1);

        ApiResult unknown = await install.HumanVerdictAsync(sena, MatchInstall.AssessmentId(again), Guid.NewGuid(), "Met", "Checked by a person.");
        (unknown.Status, unknown.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"));
    }
}
