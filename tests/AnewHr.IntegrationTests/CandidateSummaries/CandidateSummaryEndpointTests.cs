using System.Net;
using System.Text.Json;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.CandidateSummaries;

/// <summary>
/// Spec 0019 through the API on PostgreSQL: HR and the position's Hiring Manager read the same summary — blocks as the card
/// shows them, the kit's questions, the shown scorecards' findings, the two lists — and the read changes nothing (every
/// table's row count, no engine call). After the CV's replacement or removal no verdict, passage or explanation is
/// answered; from the day after the retention end only the head.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidateSummaryEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC1_AC2_AC4_HR_and_the_Hiring_Manager_read_the_same_summary_and_nothing_changes()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        MatchInstall.Ready ready = await summaries.SeededAsync();
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        string rows = await summaries.RowCountsAsync();
        int calls = install.Provider.Calls;

        ApiResult hr = await summaries.GetAsync(sena, ready.Application);
        ApiResult manager = await summaries.GetAsync(mert, ready.Application);
        ApiResult hiringManager = await summaries.GetAsync(hilal, ready.Application);

        hr.Status.ShouldBe(HttpStatusCode.OK, hr.Body);
        hr.CacheControl.ShouldBe("no-store");
        hiringManager.Status.ShouldBe(HttpStatusCode.OK, hiringManager.Body);
        hiringManager.CacheControl.ShouldBe("no-store");
        hiringManager.Body.ShouldBe(hr.Body, "the Hiring Manager, who interviewed, reads exactly what HR reads");
        manager.Body.ShouldBe(hr.Body);

        JsonElement view = hr.Json;
        (view.GetProperty("state").GetString(), view.GetProperty("stage").GetString(), view.GetProperty("archived").GetBoolean(), view.GetProperty("positionStatus").GetString())
            .ShouldBe(("Shown", "Screening", false, "Open"));
        view.GetProperty("candidateBusinessId").GetString()!.ShouldStartWith("A-");
        JsonElement[] blocks = SummaryApi.Blocks(hr);
        blocks.Select(b => b.GetProperty("criterionId").GetGuid()).ShouldBe(ready.CriterionIds);
        blocks.Select(b => b.GetProperty("text").GetString()).ShouldBe(MatchInstall.Criteria);

        // Each block's CV evidence is the card's own row (spec 0016's read); the human Not met over the engine's Met.
        JsonElement[] card = MatchInstall.Rows(await install.GetAsync(sena, ready.Application));
        foreach (JsonElement block in blocks)
        {
            JsonElement row = card.Single(r => r.GetProperty("criterionId").GetGuid() == block.GetProperty("criterionId").GetGuid());
            block.GetProperty("evidence").GetProperty("evidence").GetRawText().ShouldBe(row.GetRawText());
        }

        blocks.Select(b => (b.GetProperty("evidence").GetProperty("verdict").GetString(), b.GetProperty("evidence").GetProperty("byPerson").GetBoolean()))
            .ShouldBe([("Uncertain", false), ("Uncertain", false), ("NotMet", true)]);
        view.GetProperty("glance").GetProperty("assessment").GetRawText().ShouldBe((await install.GetAsync(sena, ready.Application)).Json.GetProperty("assessment").GetProperty("summary").GetRawText());

        // The kit's accepted question only; every shown scorecard's finding with its interviewer and note.
        blocks[0].GetProperty("questions").EnumerateArray().Select(q => (q.GetProperty("question").GetString(), q.GetProperty("listenFor").GetString()))
            .ShouldBe([(KitApi.FirstQuestion, KitApi.FirstListenFor)]);
        blocks[1].GetProperty("questions").GetArrayLength().ShouldBe(0);
        blocks[0].GetProperty("findings").EnumerateArray().Select(f => (f.GetProperty("interviewer").GetString(), f.GetProperty("finding").GetString(), f.GetProperty("note").GetString()))
            .ShouldBe([("Hilal Hiring", "NotMet", SummaryApi.HilalNote), ("Sena Specialist", "Met", SummaryApi.SenaNote)]);
        view.GetProperty("interviews").EnumerateArray().Select(i => i.GetProperty("interviewer").GetString()).ShouldBe(["Hilal Hiring", "Sena Specialist"]);
        view.GetProperty("glance").GetProperty("interviews").GetInt32().ShouldBe(2);

        // Still open: criterion 2 (Uncertain, only Still unclear / Not covered). Findings differ: criterion 1 (Met and Not met).
        view.GetProperty("stillOpen").EnumerateArray().Select(e => e.GetGuid()).ShouldBe([ready.CriterionIds[1]]);
        view.GetProperty("findingsDiffer").EnumerateArray().Select(e => e.GetGuid()).ShouldBe([ready.CriterionIds[0]]);

        // Replaced scorecard and undecided suggestions are not read.
        IReadOnlyList<string> strings = ComparisonApi.Strings(view);
        strings.ShouldNotContain(SummaryApi.ReplacedNote);
        strings.ShouldNotContain("Which failure in that pipeline taught you the most?");
        strings.ShouldNotContain("Which data roles did you hold before the current one?");

        // A pure read: every table's row count as before, no engine call.
        (await summaries.RowCountsAsync()).ShouldBe(rows);
        install.Provider.Calls.ShouldBe(calls);
    }

    [Fact]
    public async Task AC4_the_answer_has_no_score_rank_percentage_weight_fit_or_recommendation_member()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        MatchInstall.Ready ready = await summaries.SeededAsync();

        ApiResult view = await summaries.GetAsync(await install.TokenAsync("sena@acme.test"), ready.Application);

        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        ComparisonApi.PropertyNames(view.Json)
            .Where(n => n.Contains("score", StringComparison.OrdinalIgnoreCase) && !n.Contains("scorecard", StringComparison.OrdinalIgnoreCase)
                || new[] { "rank", "percent", "weight", "fit", "recommend", "strength", "majority", "tally" }.Any(stem => n.Contains(stem, StringComparison.OrdinalIgnoreCase)))
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData("replace", "CvReplaced")]
    [InlineData("remove", "CvRemoved")]
    public async Task AC3_after_the_CV_is_replaced_or_removed_no_verdict_passage_or_explanation_is_answered_and_findings_stay(string change, string state)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        MatchInstall.Ready ready = await summaries.SeededAsync();
        string sena = await install.TokenAsync("sena@acme.test");
        CvResult changed = change == "replace"
            ? await install.Cvs.ReplaceAsync(sena, ready.Candidate, ready.Cv!.Value, SyntheticCvs.TurkishPdf())
            : await install.Cvs.RemoveAsync(sena, ready.Candidate, ready.Cv!.Value);
        changed.Status.ShouldBe(HttpStatusCode.OK, changed.Text);

        ApiResult view = await summaries.GetAsync(sena, ready.Application);

        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        JsonElement glance = view.Json.GetProperty("glance");
        (glance.GetProperty("evidence").GetString(), glance.GetProperty("assessment").ValueKind).ShouldBe((state, JsonValueKind.Null));
        SummaryApi.Blocks(view).ShouldAllBe(b => b.GetProperty("evidence").ValueKind == JsonValueKind.Null);
        IReadOnlyList<string> strings = ComparisonApi.Strings(view.Json);
        strings.ShouldNotContain(MatchInstall.PipelinePassage);
        strings.ShouldNotContain(MatchInstall.SkillsPassage);
        strings.ShouldNotContain("A pipeline is named, but not its scale.");
        strings.ShouldNotContain(SummaryApi.HumanNote);
        strings.ShouldContain(SummaryApi.SenaNote, "interview findings are people's records, not CV text");
        strings.ShouldContain(KitApi.FirstQuestion);
    }

    [Fact]
    public async Task AC3_the_last_retention_day_shows_the_summary_and_the_day_after_only_its_head()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        MatchInstall.Ready ready = await summaries.SeededAsync(retentionEndsOn: CandidateApi.Iso(install.Pipeline.Candidates.Today.AddDays(1)));

        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // the retention ends today: shown
        ApiResult today = await summaries.GetAsync(await install.TokenAsync("sena@acme.test"), ready.Application);
        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // it ended yesterday
        ApiResult after = await summaries.GetAsync(await install.TokenAsync("hilal@acme.test"), ready.Application);

        (today.Status, today.Json.GetProperty("state").GetString()).ShouldBe((HttpStatusCode.OK, "Shown"));
        today.Body.ShouldContain(SummaryApi.SenaNote);
        after.Status.ShouldBe(HttpStatusCode.OK, after.Body);
        JsonElement ended = after.Json;
        (ended.GetProperty("state").GetString(), ended.GetProperty("glance").ValueKind, ended.GetProperty("blocks").GetArrayLength(), ended.GetProperty("interviews").GetArrayLength())
            .ShouldBe(("RetentionEnded", JsonValueKind.Null, 0, 0));
        (ended.GetProperty("stillOpen").GetArrayLength(), ended.GetProperty("findingsDiffer").GetArrayLength()).ShouldBe((0, 0));
        ended.GetProperty("candidateBusinessId").GetString()!.ShouldStartWith("A-");
        IReadOnlyList<string> strings = ComparisonApi.Strings(ended);
        foreach (string absent in new[] { MatchInstall.PipelinePassage, "A pipeline is named, but not its scale.", KitApi.FirstQuestion, SummaryApi.SenaNote, SummaryApi.HilalNote, SummaryApi.HumanNote })
        {
            strings.ShouldNotContain(absent);
        }
    }

    [Fact]
    public async Task AC3_an_application_never_assessed_answers_not_assessed_and_its_interviews()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        (await summaries.Kits.SubmitAsync(sena, ready.Application, summaries.Kits.Today, null, (ready.CriterionIds[0], "Met", SummaryApi.SenaNote), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null)))
            .Status.ShouldBe(HttpStatusCode.OK);

        ApiResult view = await summaries.GetAsync(sena, ready.Application);

        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        view.Json.GetProperty("glance").GetProperty("evidence").GetString().ShouldBe("NotAssessed");
        SummaryApi.Blocks(view).ShouldAllBe(b => b.GetProperty("evidence").ValueKind == JsonValueKind.Null);
        view.Json.GetProperty("stillOpen").EnumerateArray().Select(e => e.GetGuid()).ShouldBe([ready.CriterionIds[1], ready.CriterionIds[2]]);
        view.Json.GetProperty("interviews").GetArrayLength().ShouldBe(1);
    }
}
