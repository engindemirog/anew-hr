using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.MatchAssessments;

/// <summary>
/// Spec 0017, AC-1 to AC-4 and AC-6 through the API: the comparison of a position's applications reads spec 0016's newest
/// assessments as the card shows them, in a neutral order, writes nothing and calls no engine; refusals and "not found"
/// never carry a partial grid. Synthetic people and CVs only.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class ComparisonEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    // ---- AC-1, AC-2 ----

    [Theory]
    [InlineData("sena@acme.test")]
    [InlineData("mert@acme.test")]
    public async Task AC1_HR_compares_two_then_four_applications_one_archived_in_added_order_with_heads_and_cells_and_nothing_changes(string email)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        (Guid position, Guid[] criteria) = await comparison.PositionAsync(sena);
        Guid[] apps = new Guid[4];
        for (int i = 0; i < apps.Length; i++)
        {
            apps[i] = (await comparison.ApplicationAsync(sena, position, i)).Application;
            install.Positions.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        sena = await install.TokenAsync("sena@acme.test");
        await install.AssessedAsync(sena, apps[0], ComparisonApi.Typical);
        Guid swapped = MatchInstall.AssessmentId(await install.AssessedAsync(sena, apps[1], ComparisonApi.Swapped));
        await install.AssessedAsync(sena, apps[3], ComparisonApi.Typical);
        string mert = await install.TokenAsync("mert@acme.test");
        (await install.HumanVerdictAsync(mert, swapped, criteria[0], "Met", "Python shown in the take-home task.")).Status.ShouldBe(HttpStatusCode.OK);
        await install.Pipeline.ArchivedAsync(sena, apps[3]);
        var states = await Task.WhenAll(apps.Select(install.Pipeline.StateAsync));
        (int entries, int assessments, int verdicts, int calls) =
            ((await install.Pipeline.EntriesAsync()).Count, (await install.StoredAsync()).Count, (await install.HumanVerdictsAsync()).Count, install.Provider.Calls);
        string hr = await install.TokenAsync(email);

        ApiResult two = await comparison.CompareAsync(hr, position, apps[1], apps[0]);
        ApiResult four = await comparison.CompareAsync(hr, position, apps[3], apps[1], apps[2], apps[0]);

        foreach (ApiResult view in new[] { two, four })
        {
            view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
            view.CacheControl.ShouldBe("no-store");
            view.Json.GetProperty("criteria").EnumerateArray().Select(c => (c.GetProperty("id").GetGuid(), c.GetProperty("text").GetString(), c.GetProperty("type").GetString()))
                .ShouldBe([(criteria[1], "Streaming data pipelines", "Required"), (criteria[2], "10+ years of data engineering", "Required"), (criteria[0], "Python", "Preferred")]);
            view.Body.ShouldNotContain("A criterion removed before opening");
        }

        ComparisonApi.Columns(two).Select(c => c.GetProperty("applicationId").GetGuid()).ShouldBe([apps[0], apps[1]]);
        JsonElement[] columns = ComparisonApi.Columns(four);
        columns.Select(c => c.GetProperty("applicationId").GetGuid()).ShouldBe(apps);
        columns.Select(c => (c.GetProperty("stage").GetString(), c.GetProperty("archived").GetBoolean(), c.GetProperty("state").GetString(), c.GetProperty("earlierEngineVersion").GetBoolean()))
            .ShouldBe([("Screening", false, "Assessed", false), ("Screening", false, "Assessed", false), ("Screening", false, "NotAssessed", false), ("Screening", true, "Assessed", false)]);
        columns.ShouldAllBe(c => BusinessId().IsMatch(c.GetProperty("candidateBusinessId").GetString()!));
        Summary(columns[0]).ShouldBe((2, 3, 0, 0));
        Summary(columns[1]).ShouldBe((2, 3, 0, 1), "the human Met on Python is counted, as on the card");
        columns[2].GetProperty("summary").ValueKind.ShouldBe(JsonValueKind.Null);
        columns[2].GetProperty("cells").GetArrayLength().ShouldBe(0);

        // Cells in row order; the human verdict is the cell's, the engine's shown verdict stays in its evidence.
        Cells(columns[0]).ShouldBe([("Met", false), ("NotMet", false), ("Met", false)]);
        Cells(columns[1]).ShouldBe([("NotMet", false), ("Met", false), ("Met", true)]);
        JsonElement python = columns[1].GetProperty("cells")[2];
        JsonElement evidence = python.GetProperty("evidence");
        (evidence.GetProperty("verdict").GetString(), evidence.GetProperty("humanVerdict").GetProperty("actorName").GetString(), evidence.GetProperty("humanVerdict").GetProperty("note").GetString())
            .ShouldBe(("NotMet", "Mert Manager", "Python shown in the take-home task."));
        evidence.GetProperty("passages").EnumerateArray().Select(p => (p.GetProperty("text").GetString(), p.GetProperty("page").GetInt32())).ShouldBe([(MatchInstall.SkillsPassage, 1)]);

        // Each cell equals the row on that application's card (spec 0016's read).
        foreach (int i in new[] { 0, 1, 3 })
        {
            JsonElement[] card = MatchInstall.Rows(await install.GetAsync(hr, apps[i]));
            foreach (JsonElement cell in columns[i].GetProperty("cells").EnumerateArray())
            {
                JsonElement row = card.Single(r => r.GetProperty("criterionId").GetGuid() == cell.GetProperty("criterionId").GetGuid());
                cell.GetProperty("evidence").GetRawText().ShouldBe(row.GetRawText());
            }
        }

        // A pure read: no engine call, no audit entry, no record, no stage or archive change.
        install.Provider.Calls.ShouldBe(calls);
        (await install.Pipeline.EntriesAsync()).Count.ShouldBe(entries);
        (await install.StoredAsync()).Count.ShouldBe(assessments);
        (await install.HumanVerdictsAsync()).Count.ShouldBe(verdicts);
        (await Task.WhenAll(apps.Select(install.Pipeline.StateAsync))).ShouldBe(states);
    }

    [Fact]
    public async Task AC6_the_answer_has_no_score_rank_percentage_weight_or_order_member()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        (Guid position, _) = await comparison.PositionAsync(sena);
        Guid a = (await comparison.ApplicationAsync(sena, position, 0)).Application;
        Guid b = (await comparison.ApplicationAsync(sena, position, 1)).Application;
        await install.AssessedAsync(sena, a, ComparisonApi.Typical);
        await install.AssessedAsync(sena, b, ComparisonApi.Swapped);

        ApiResult view = await comparison.CompareAsync(sena, position, b, a);

        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        ComparisonApi.PropertyNames(view.Json).Where(n => Ranking().IsMatch(n)).ShouldBeEmpty();
        ComparisonApi.Columns(view).Select(c => c.GetProperty("applicationId").GetGuid()).ShouldBe([a, b]);
    }

    // ---- AC-3 ----

    [Fact]
    public async Task AC3_columns_whose_CV_was_replaced_or_removed_carry_no_verdict_passage_or_explanation()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        (Guid position, _) = await comparison.PositionAsync(sena);
        var replaced = await comparison.ApplicationAsync(sena, position, 0);
        var removed = await comparison.ApplicationAsync(sena, position, 1);
        var kept = await comparison.ApplicationAsync(sena, position, 2);
        foreach (Guid app in new[] { replaced.Application, removed.Application, kept.Application })
        {
            await install.AssessedAsync(sena, app, ComparisonApi.Typical);
        }

        (await install.Cvs.ReplaceAsync(sena, replaced.Candidate, replaced.Cv!.Value, SyntheticCvs.TurkishPdf())).Status.ShouldBe(HttpStatusCode.OK);
        (await install.Cvs.RemoveAsync(sena, removed.Candidate, removed.Cv!.Value)).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult view = await comparison.CompareAsync(sena, position, replaced.Application, removed.Application, kept.Application);

        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        JsonElement[] columns = ComparisonApi.Columns(view);
        columns.Select(c => (c.GetProperty("state").GetString(), c.GetProperty("summary").ValueKind, c.GetProperty("cells").GetArrayLength()))
            .ShouldBe([("CvReplaced", JsonValueKind.Null, 0), ("CvRemoved", JsonValueKind.Null, 0), ("Assessed", JsonValueKind.Object, 3)]);
        IReadOnlyList<string> strings = ComparisonApi.Strings(view.Json);
        strings.Count(s => s == MatchInstall.PipelinePassage).ShouldBe(1, "only the kept column quotes its CV");
        strings.Count(s => s == "Built a streaming pipeline with Kafka and Spark.").ShouldBe(1);
    }

    [Fact]
    public async Task AC3_the_last_retention_day_shows_the_assessment_and_the_day_after_shows_nothing_of_it()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        (Guid position, _) = await comparison.PositionAsync(sena);
        Guid ending = (await comparison.ApplicationAsync(sena, position, 0, retentionEndsOn: CandidateApi.Iso(install.Pipeline.Candidates.Today.AddDays(1)))).Application;
        Guid other = (await comparison.ApplicationAsync(sena, position, 1, cv: false)).Application;
        await install.AssessedAsync(sena, ending, ComparisonApi.Typical);

        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // the retention ends today: shown
        sena = await install.TokenAsync("sena@acme.test");
        ApiResult today = await comparison.CompareAsync(sena, position, ending, other);
        install.Positions.Clock.Advance(TimeSpan.FromDays(1)); // it ended yesterday
        sena = await install.TokenAsync("sena@acme.test");
        ApiResult after = await comparison.CompareAsync(sena, position, ending, other);

        ComparisonApi.Column(today, ending).GetProperty("state").GetString().ShouldBe("Assessed");
        today.Body.ShouldContain(MatchInstall.PipelinePassage);
        JsonElement ended = ComparisonApi.Column(after, ending);
        (ended.GetProperty("state").GetString(), ended.GetProperty("summary").ValueKind, ended.GetProperty("cells").GetArrayLength(), ended.GetProperty("earlierEngineVersion").GetBoolean())
            .ShouldBe(("RetentionEnded", JsonValueKind.Null, 0, false));
        ComparisonApi.Strings(after.Json).ShouldNotContain(MatchInstall.PipelinePassage);
        ComparisonApi.Column(after, other).GetProperty("state").GetString().ShouldBe("NotAssessed");
    }

    // ---- AC-4 ----

    [Fact]
    public async Task AC4_one_or_five_applications_or_one_named_twice_are_refused_and_two_and_four_are_accepted()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        (Guid position, _) = await comparison.PositionAsync(sena);
        Guid[] apps = new Guid[4];
        for (int i = 0; i < apps.Length; i++)
        {
            apps[i] = (await comparison.ApplicationAsync(sena, position, i, cv: false)).Application;
        }

        foreach ((Guid[] named, string code) in new[]
                 {
                     ([apps[0]], "comparison.count"),
                     ([.. apps, Guid.NewGuid()], "comparison.count"),
                     ([], "comparison.count"),
                     (new[] { apps[0], apps[1], apps[0] }, "comparison.duplicate"),
                 })
        {
            ApiResult refused = await comparison.CompareAsync(sena, position, named);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"), refused.Body);
            refused.Json.GetProperty("errors").GetProperty("applicationIds").EnumerateArray().Select(e => e.GetString()).ShouldBe([code]);
            refused.Body.ShouldNotContain("columns");
        }

        (await comparison.CompareAsync(sena, position, apps[0], apps[1])).Status.ShouldBe(HttpStatusCode.OK);
        (await comparison.CompareAsync(sena, position, apps)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AC4_an_unknown_or_malformed_application_or_one_of_another_position_or_organization_answers_not_found_with_no_partial_grid()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        (Guid position, _) = await comparison.PositionAsync(sena);
        (Guid otherPosition, _) = await comparison.PositionAsync(sena);
        Guid a = (await comparison.ApplicationAsync(sena, position, 0)).Application;
        Guid b = (await comparison.ApplicationAsync(sena, position, 1, cv: false)).Application;
        Guid elsewhere = (await comparison.ApplicationAsync(sena, otherPosition, 2, cv: false)).Application;
        await install.AssessedAsync(sena, a, ComparisonApi.Typical);

        // Fix round 1, L-1: another organization's application named on the own position, beside an own one.
        string gizem = await install.TokenAsync("gizem@globex.test");
        (Guid globexPosition, _) = await comparison.PositionAsync(gizem, install.Positions.GlobexHiringManager.Id);
        Guid foreign = (await comparison.ApplicationAsync(gizem, globexPosition, 3, cv: false)).Application;

        ApiResult[] answers =
        [
            await comparison.CompareAsync(sena, position, a, Guid.NewGuid()),
            await comparison.CompareAsync(sena, position, a, elsewhere),
            await comparison.CompareAsync(sena, position, a, foreign),
            await comparison.CompareRawAsync(sena, position, a.ToString(), "A-0001"),
            await comparison.CompareAsync(sena, Guid.NewGuid(), a, b),
            await comparison.CompareAsync(sena, otherPosition, a, b),
        ];

        foreach (ApiResult answer in answers)
        {
            (answer.Status, answer.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), answer.Body);
            answer.Body.ShouldNotContain("columns");
            answer.Body.ShouldNotContain(MatchInstall.PipelinePassage);
        }

        (await comparison.CompareAsync(sena, position, a, b)).Status.ShouldBe(HttpStatusCode.OK);
    }

    // ---- Answer size (plan, Risks) ----

    [Fact]
    public async Task Four_applications_by_thirty_criteria_with_three_passages_each_are_read_in_one_answer()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string[] texts = [.. Enumerable.Range(1, 30).Select(n => $"Criterion number {n}")];
        Guid position = await install.Positions.Positions.InStatusAsync(sena, PositionStatus.Draft, install.Positions.Hilal.Id);
        await install.Positions.Positions.WithCriteriaAsync(sena, position, texts);
        (await install.Positions.Positions.ChangeStatusAsync(sena, position, "open", await install.Positions.Positions.VersionAsync(sena, position))).Status.ShouldBe(HttpStatusCode.OK);
        string answer = MatchInstall.Answer([.. Enumerable.Range(1, 30).Select(n => (n, "met", $"Evidence for row {n} is quoted.", new[] { MatchInstall.PipelinePassage, MatchInstall.SkillsPassage, MatchInstall.HistoryPassage }))]);
        Guid[] apps = new Guid[4];
        for (int i = 0; i < apps.Length; i++)
        {
            apps[i] = (await comparison.ApplicationAsync(sena, position, i)).Application;
            await install.AssessedAsync(sena, apps[i], answer);
        }

        await comparison.CompareAsync(sena, position, apps); // warm-up
        var watch = Stopwatch.StartNew();
        ApiResult view = await comparison.CompareAsync(sena, position, apps);
        watch.Stop();

        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        ComparisonApi.Columns(view).Sum(c => c.GetProperty("cells").GetArrayLength()).ShouldBe(120);
        ComparisonApi.Strings(view.Json).Count(s => s == MatchInstall.PipelinePassage).ShouldBe(120);
        TestContext.Current.TestOutputHelper?.WriteLine($"4 x 30 comparison: {view.Body.Length} characters in {watch.ElapsedMilliseconds} ms");
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10), "a hang guard, not a benchmark");
    }

    private static (int Met, int Total, int Uncertain, int ByPerson) Summary(JsonElement column)
    {
        JsonElement s = column.GetProperty("summary");
        return (s.GetProperty("met").GetInt32(), s.GetProperty("total").GetInt32(), s.GetProperty("uncertain").GetInt32(), s.GetProperty("byPerson").GetInt32());
    }

    private static (string?, bool)[] Cells(JsonElement column) =>
        [.. column.GetProperty("cells").EnumerateArray().Select(c => (c.GetProperty("verdict").GetString(), c.GetProperty("byPerson").GetBoolean()))];

    [GeneratedRegex(@"^A-\d{4}$")]
    private static partial Regex BusinessId();

    [GeneratedRegex("score|rank|percent|weight|best|order|sort", RegexOptions.IgnoreCase)]
    private static partial Regex Ranking();
}
