using System.Net;
using System.Text;
using System.Text.Json;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Engine;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.InterviewKits;

/// <summary>
/// Spec 0018 through the API on PostgreSQL: HR asks once for the <i>Uncertain</i> rows, decides suggestions, changes the
/// kit and records a scorecard; the Hiring Manager reads the kit and records a scorecard only; another organization does
/// not find it; bodies hold the business id only, the stored words are sealed and the logs hold ids and figures.
/// </summary>
[Trait("Category", "Integration")]
public sealed class InterviewKitEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly string[] Identity = [SyntheticCvs.Oliver.FullName, "Oliver", "Brennan", SyntheticCvs.Oliver.Email, SyntheticCvs.Oliver.Phone];

    [Fact]
    public async Task AC1_AC3_AC6_AC7_HR_asks_for_the_uncertain_rows_decides_changes_the_kit_and_records_a_scorecard()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);

        ApiResult suggested = await kits.SuggestedAsync(sena, ready.Application);

        suggested.CacheControl.ShouldBe("no-store");
        JsonElement sent = install.DataSent(1);
        sent.GetProperty("criteria").EnumerateArray().Select(c => c.GetProperty("text").GetString()).ShouldBe([MatchInstall.Criteria[0], MatchInstall.Criteria[1]]);
        sent.GetProperty("criteria")[0].GetProperty("evidence").EnumerateArray().Select(e => e.GetString()).ShouldBe([MatchInstall.PipelinePassage]);
        string raw = sent.GetRawText();
        foreach (string absent in Identity.Append(MatchInstall.SkillsPassage).Append(MatchInstall.HistoryPassage))
        {
            raw.ShouldNotContain(absent, Case.Insensitive);
        }

        (await install.EngineCallsAsync()).Select(c => (c.Purpose, c.Outcome)).ShouldBe(
            [(EnginePurpose.MatchAssessment, EngineOutcome.Succeeded), (EnginePurpose.InterviewQuestions, EngineOutcome.Succeeded)]);
        JsonElement run = suggested.Json.GetProperty("run");
        (run.GetProperty("kept").GetInt32(), run.GetProperty("model").GetString()).ShouldBe((3, "claude-opus-5-5"));
        KitApi.Groups(suggested).Select(g => g.GetProperty("suggestions").GetArrayLength()).ShouldBe([2, 1, 0]);
        Guid[] suggestions = KitApi.SuggestionIds(suggested);

        (await kits.AcceptAsync(sena, suggestions[0])).Status.ShouldBe(HttpStatusCode.OK);
        (await kits.AcceptAsync(sena, suggestions[1], "Which pipeline failure taught you the most, and why?", "Describes a failure, its cause and the fix.")).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult dismissed = await kits.DismissAsync(sena, suggestions[2]);
        dismissed.Status.ShouldBe(HttpStatusCode.OK, dismissed.Body);
        ApiResult again = await kits.DismissAsync(sena, suggestions[2]);
        (again.Status, again.Code).ShouldBe((HttpStatusCode.Conflict, "kit.decided"));
        ApiResult added = await kits.AddAsync(sena, ready.Application, ready.CriterionIds[2], "Which Python libraries do you reach for first?");
        added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        Guid own = KitApi.QuestionIds(added).Last();
        ApiResult removed = await kits.RemoveAsync(sena, own);
        removed.Json.GetProperty("kitCount").GetInt32().ShouldBe(2);

        (await kits.DecisionsAsync()).Select(d => d.Kind).Order().ShouldBe(
            [InterviewQuestionDecisionKind.Accepted, InterviewQuestionDecisionKind.AcceptedWithChanges, InterviewQuestionDecisionKind.Dismissed]);
        (await kits.KitQuestionsAsync()).Select(q => q.Origin).ShouldBe([KitQuestionOrigin.EngineAccepted, KitQuestionOrigin.EngineEdited, KitQuestionOrigin.Human]);

        ApiResult submitted = await kits.SubmitAsync(
            sena, ready.Application, kits.Today, null,
            (ready.CriterionIds[0], "Met", "Moved two terabytes a day through the pipeline."), (ready.CriterionIds[1], "StillUnclear", null), (ready.CriterionIds[2], "NotCovered", null));
        submitted.Status.ShouldBe(HttpStatusCode.OK, submitted.Body);
        Guid scorecard = submitted.Json.GetProperty("myScorecardId").GetGuid();
        ApiResult replaced = await kits.SubmitAsync(
            sena, ready.Application, kits.Today, scorecard,
            (ready.CriterionIds[0], "Met", "Moved two terabytes a day through the pipeline."), (ready.CriterionIds[1], "NotMet", "Four years of data work in all."), (ready.CriterionIds[2], "NotCovered", null));
        replaced.Status.ShouldBe(HttpStatusCode.OK, replaced.Body);
        ApiResult stale = await kits.SubmitAsync(sena, ready.Application, kits.Today, scorecard, (ready.CriterionIds[0], "NotCovered", null), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));
        (stale.Status, stale.Code).ShouldBe((HttpStatusCode.Conflict, "kit.changed"));
        (await kits.ScorecardsAsync()).Select(s => s.ReplacesId).ShouldBe([null, scorecard]);
        ApiResult read = await kits.ScorecardAsync(sena, replaced.Json.GetProperty("myScorecardId").GetGuid());
        read.Json.GetProperty("blocks").EnumerateArray().Select(b => b.GetProperty("finding").GetString()).ShouldBe(["Met", "NotMet", "NotCovered"]);
        read.CacheControl.ShouldBe("no-store");
        ApiResult earlier = await kits.ScorecardAsync(sena, scorecard);
        (earlier.Status, earlier.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), "a replaced scorecard is stored, not read (B-123; VERIFY r1 Info-3)");
        (await install.HumanVerdictsAsync()).ShouldBeEmpty("a scorecard never changes the matrix");
    }

    [Fact]
    public async Task AC8_the_Hiring_Manager_reads_the_kit_without_suggestions_records_a_scorecard_and_changes_nothing_else()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid suggestion = KitApi.SuggestionIds(await kits.SuggestedAsync(sena, ready.Application))[0];
        (await kits.AcceptAsync(sena, KitApi.SuggestionIds(await kits.GetAsync(sena, ready.Application))[1])).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult read = await kits.GetAsync(hilal, ready.Application);

        read.Status.ShouldBe(HttpStatusCode.OK, read.Body);
        (read.Json.GetProperty("suggest").ValueKind, read.Json.GetProperty("run").ValueKind).ShouldBe((JsonValueKind.Null, JsonValueKind.Null));
        KitApi.SuggestionIds(read).ShouldBeEmpty();
        read.Body.ShouldNotContain(KitApi.FirstQuestion);
        read.Json.GetProperty("kitCount").GetInt32().ShouldBe(1);
        foreach (ApiResult refused in new[]
                 {
                     await kits.SuggestAsync(hilal, ready.Application),
                     await kits.AcceptAsync(hilal, suggestion),
                     await kits.DismissAsync(hilal, suggestion),
                     await kits.AddAsync(hilal, ready.Application, ready.CriterionIds[0], "Which clusters did you run?"),
                     await kits.RemoveAsync(hilal, KitApi.QuestionIds(read)[0]),
                 })
        {
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), refused.Body);
        }

        ApiResult submitted = await kits.SubmitAsync(
            hilal, ready.Application, kits.Today, null, (ready.CriterionIds[0], "NotCovered", null), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));
        submitted.Status.ShouldBe(HttpStatusCode.OK, submitted.Body);
        install.Provider.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task AC8_another_position_s_Hiring_Manager_and_another_organization_do_not_find_it_and_Admin_and_Employee_are_refused()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        ApiResult suggested = await kits.SuggestedAsync(sena, ready.Application);
        Guid suggestion = KitApi.SuggestionIds(suggested)[0];
        Guid scorecard = (await kits.SubmitAsync(
            sena, ready.Application, kits.Today, null, (ready.CriterionIds[0], "NotCovered", null), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null)))
            .Json.GetProperty("myScorecardId").GetGuid();

        string oya = await install.TokenAsync("oya@acme.test");
        (await kits.GetAsync(oya, ready.Application)).Code.ShouldBe("not-found");
        (await kits.ScorecardAsync(oya, scorecard)).Code.ShouldBe("not-found");
        string gizem = await install.TokenAsync("gizem@globex.test");
        foreach (ApiResult notFound in new[]
                 {
                     await kits.GetAsync(gizem, ready.Application),
                     await kits.SuggestAsync(gizem, ready.Application),
                     await kits.AcceptAsync(gizem, suggestion),
                     await kits.DismissAsync(gizem, suggestion),
                     await kits.AddAsync(gizem, ready.Application, ready.CriterionIds[0], "Which clusters did you run?"),
                     await kits.SubmitAsync(gizem, ready.Application, kits.Today, null, (ready.CriterionIds[0], "NotCovered", null)),
                     await kits.ScorecardAsync(gizem, scorecard),
                 })
        {
            (notFound.Status, notFound.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), notFound.Body);
        }

        foreach (string email in new[] { "ada@acme.test", "emre@acme.test" })
        {
            string token = await install.TokenAsync(email);
            foreach (ApiResult refused in new[] { await kits.GetAsync(token, ready.Application), await kits.SuggestAsync(token, ready.Application), await kits.ScorecardAsync(token, scorecard) })
            {
                (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), email);
            }
        }

        (await kits.DecisionsAsync()).ShouldBeEmpty();
        (await kits.ScorecardsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC9_bodies_hold_the_business_id_only_the_stored_words_are_sealed_and_logs_hold_ids_and_figures()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        ApiResult suggested = await kits.SuggestedAsync(sena, ready.Application);
        const string note = "Moved two terabytes a day through the pipeline.";
        ApiResult submitted = await kits.SubmitAsync(
            sena, ready.Application, kits.Today, null, (ready.CriterionIds[0], "Met", note), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));

        foreach (ApiResult body in new[] { suggested, submitted, await kits.GetAsync(sena, ready.Application) })
        {
            body.Json.GetProperty("candidateBusinessId").GetString()!.ShouldStartWith("A-");
            foreach (string absent in Identity)
            {
                body.Body.ShouldNotContain(absent, Case.Insensitive);
            }
        }

        foreach (byte[] sealedBytes in (await kits.TextsAsync()).Select(t => t.Sealed))
        {
            string asText = Encoding.UTF8.GetString(sealedBytes);
            asText.ShouldNotContain("pipeline", Case.Insensitive);
            asText.ShouldNotContain("Listen", Case.Insensitive);
        }

        string logs = install.LogText();
        foreach (string absent in Identity.Append(KitApi.FirstQuestion).Append(KitApi.FirstListenFor).Append(note))
        {
            logs.ShouldNotContain(absent, Case.Insensitive);
        }
    }

    [Theory]
    [InlineData("replace")]
    [InlineData("remove")]
    public async Task AC9_replacing_or_removing_the_CV_deletes_the_suggestion_words_and_keeps_kit_decisions_and_scorecards(string change)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid[] suggestions = KitApi.SuggestionIds(await kits.SuggestedAsync(sena, ready.Application));
        (await kits.AcceptAsync(sena, suggestions[0])).Status.ShouldBe(HttpStatusCode.OK);
        (await kits.TextsAsync()).Count.ShouldBe(3);

        CvResult changed = change == "replace"
            ? await install.Cvs.ReplaceAsync(sena, ready.Candidate, ready.Cv!.Value, SyntheticCvs.TurkishPdf())
            : await install.Cvs.RemoveAsync(sena, ready.Candidate, ready.Cv!.Value);
        changed.Status.ShouldBe(HttpStatusCode.OK, changed.Text);

        (await kits.TextsAsync()).ShouldBeEmpty();
        (await kits.RunsAsync()).Count.ShouldBe(1);
        (await kits.DecisionsAsync()).Count.ShouldBe(1);
        ApiResult read = await kits.GetAsync(sena, ready.Application);
        KitApi.SuggestionIds(read).ShouldBeEmpty();
        read.Json.GetProperty("kitCount").GetInt32().ShouldBe(1);
        read.Body.ShouldContain(KitApi.FirstQuestion, customMessage: "the kit question is the organization's own text");
        ApiResult late = await kits.AcceptAsync(sena, suggestions[1]);
        (late.Status, late.Code).ShouldBe((HttpStatusCode.Conflict, "kit.changed"));
        ApiResult refused = await kits.SuggestAsync(sena, ready.Application);
        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "kit.evidence-deleted"));
    }

    [Fact]
    public async Task AC6_AC7_field_rules_are_400_with_codes_and_a_closed_position_still_takes_a_scorecard()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid suggestion = KitApi.SuggestionIds(await kits.SuggestedAsync(sena, ready.Application))[0];

        ApiResult shortQuestion = await kits.AcceptAsync(sena, suggestion, "Too short", "Names volumes and peaks.");
        (shortQuestion.Status, shortQuestion.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"));
        shortQuestion.Body.ShouldContain("kit.question-length");
        ApiResult lineBreak = await kits.AddAsync(sena, ready.Application, ready.CriterionIds[0], "How did you\nscale it?");
        lineBreak.Body.ShouldContain("kit.line-break");
        ApiResult noNote = await kits.SubmitAsync(sena, ready.Application, kits.Today, null, (ready.CriterionIds[0], "Met", null), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));
        (noNote.Status, noNote.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"));
        noNote.Body.ShouldContain("scorecard.note-required");
        string tomorrow = DateOnly.FromDateTime(install.Positions.Clock.GetUtcNow().UtcDateTime).AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        (await kits.SubmitAsync(sena, ready.Application, tomorrow, null, (ready.CriterionIds[0], "NotCovered", null))).Body.ShouldContain("scorecard.date");
        ApiResult missing = await kits.SubmitAsync(sena, ready.Application, kits.Today, null, (ready.CriterionIds[0], "NotCovered", null));
        (missing.Status, missing.Code).ShouldBe((HttpStatusCode.Conflict, "kit.changed"));

        (await install.Positions.Positions.ChangeStatusAsync(sena, ready.Position, "close", await install.Positions.Positions.VersionAsync(sena, ready.Position))).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult closed = await kits.SuggestAsync(sena, ready.Application);
        (closed.Status, closed.Code).ShouldBe((HttpStatusCode.Conflict, "kit.position-not-open"));
        (await kits.SubmitAsync(sena, ready.Application, kits.Today, null, (ready.CriterionIds[0], "NotCovered", null), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null)))
            .Status.ShouldBe(HttpStatusCode.OK);
        (await kits.KitQuestionsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC4_AC8_the_last_retention_day_still_asks_and_the_day_after_refuses_and_shows_nothing()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena, retentionEndsOn: CandidateApi.Iso(install.Pipeline.Candidates.Today.AddDays(1)));

        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // the retention ends today: still asked
        sena = await install.TokenAsync("sena@acme.test");
        await kits.SuggestedAsync(sena, ready.Application);
        ApiResult submitted = await kits.SubmitAsync(
            sena, ready.Application, kits.Today, null, (ready.CriterionIds[0], "NotCovered", null), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));
        Guid scorecard = submitted.Json.GetProperty("myScorecardId").GetGuid();
        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // it ended yesterday
        sena = await install.TokenAsync("sena@acme.test");

        ApiResult refused = await kits.SuggestAsync(sena, ready.Application);
        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "kit.retention-ended"));
        install.Provider.Calls.ShouldBe(2);
        ApiResult read = await kits.GetAsync(sena, ready.Application);
        read.Json.GetProperty("retentionEnded").GetBoolean().ShouldBeTrue();
        (KitApi.Groups(read).Length, read.Json.GetProperty("scorecards").GetArrayLength()).ShouldBe((0, 0));
        read.Body.ShouldNotContain(KitApi.FirstQuestion);
        ApiResult scorecardRead = await kits.ScorecardAsync(sena, scorecard);
        (scorecardRead.Status, scorecardRead.Code).ShouldBe((HttpStatusCode.Conflict, "kit.retention-ended"));
    }

    [Fact]
    public async Task AC4_a_second_request_while_one_runs_is_already_running_and_reaches_no_engine()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        await install.AssessedAsync(sena, ready.Application, KitApi.TwoUncertain);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var arrived = new SemaphoreSlim(0);
        // Every wait is bounded (VERIFY round 1 Info-1, break B5): with the claim gone the second request also reaches the
        // engine and waits for the release, so an unbounded wait hung CI instead of turning red.
        TimeSpan bound = TimeSpan.FromSeconds(15);
        install.Provider.DuringCall = async _ =>
        {
            arrived.Release();
            await release.Task.WaitAsync(bound * 2, MatchInstall.Ct);
        };
        install.Provider.Script.Enqueue(KitApi.Questions);

        Task<ApiResult> first = kits.SuggestAsync(sena, ready.Application);
        try
        {
            (await arrived.WaitAsync(bound, MatchInstall.Ct)).ShouldBeTrue();
            ApiResult running = await kits.GetAsync(mert, ready.Application).WaitAsync(bound, MatchInstall.Ct);
            running.Json.GetProperty("suggest").GetProperty("unavailable").GetString().ShouldBe("Running", "the view names another session's running request (F-2)");
            ApiResult second = await kits.SuggestAsync(mert, ready.Application).WaitAsync(bound, MatchInstall.Ct);
            (second.Status, second.Code).ShouldBe((HttpStatusCode.Conflict, "kit.running"));
        }
        finally
        {
            release.TrySetResult();
        }

        (await first.WaitAsync(bound, MatchInstall.Ct)).Status.ShouldBe(HttpStatusCode.OK);
        install.Provider.Calls.ShouldBe(2);
        (await kits.RunsAsync()).Count.ShouldBe(1);
        ApiResult after = await kits.GetAsync(mert, ready.Application).WaitAsync(bound, MatchInstall.Ct);
        after.Json.GetProperty("suggest").GetProperty("unavailable").ValueKind.ShouldBe(JsonValueKind.Null, "the claim ends with the request");
    }

    [Fact]
    public async Task AC5_an_unavailable_engine_is_503_with_its_reason_and_stores_nothing()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        await install.AssessedAsync(sena, ready.Application, KitApi.TwoUncertain);
        install.Provider.Script.Enqueue("not json");
        install.Provider.Script.Enqueue("not json");
        install.Provider.Script.Enqueue("not json");

        ApiResult refused = await kits.SuggestAsync(sena, ready.Application);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.ServiceUnavailable, "engine-unavailable"));
        refused.Json.GetProperty("reason").GetString().ShouldBe("InvalidAnswer");
        (await kits.RunsAsync()).ShouldBeEmpty();
        (await install.EngineCallsAsync()).Last().Outcome.ShouldNotBe(EngineOutcome.Succeeded);
    }
}
