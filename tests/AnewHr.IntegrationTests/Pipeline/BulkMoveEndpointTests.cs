using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0020, AC-4 to AC-7 through the API on PostgreSQL: Move several on each column, 1 and 50, entries with one
/// reason and one bulk reference written oldest first, notes copied; every refusal refuses the batch whole and lists
/// each refused application masked; races between a single move and a batch and between two batches; roles,
/// another organization and the masked answers and logs.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BulkMoveEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Note = "Note-Bx41: moved together after the panel.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary><paramref name="count"/> applications of <paramref name="position"/> moved one by one to <paramref name="stage"/>, oldest first.</summary>
    private static async Task<List<Guid>> InStageAsync(PipelineApi pipeline, string token, Guid position, ApplicationStage stage, int count, string prefix = "p", string? retentionEndsOn = "next-year")
    {
        List<Guid> ids = [];
        for (int i = 0; i < count; i++)
        {
            Guid id = await pipeline.ApplicationAsync(token, position, fullName: $"Person {prefix}{i}", email: $"{prefix}{i}@example.test", retentionEndsOn: retentionEndsOn);
            for (ApplicationStage next = ApplicationStage.Interview; next <= stage; next++)
            {
                await pipeline.MovedAsync(token, id, next);
            }

            pipeline.Install.Clock.Advance(TimeSpan.FromSeconds(1));
            ids.Add(id);
        }

        return ids;
    }

    private static async Task<List<(Guid Id, uint Version)>> ItemsAsync(PipelineApi pipeline, string token, IEnumerable<Guid> ids)
    {
        List<(Guid, uint)> items = [];
        foreach (Guid id in ids)
        {
            items.Add((id, await pipeline.VersionAsync(token, id)));
        }

        return items;
    }

    private static Dictionary<string, int> Columns(ApiResult board) =>
        board.Json.GetProperty("applications").EnumerateArray().Where(a => !a.GetProperty("archived").GetBoolean())
            .GroupBy(a => a.GetProperty("stage").GetString()!).ToDictionary(g => g.Key, g => g.Count());

    private static IEnumerable<(Guid Id, string? BusinessId, string Code)> Refused(ApiResult answer) =>
        answer.Json.GetProperty("refused").EnumerateArray().Select(r => (
            r.GetProperty("applicationId").GetGuid(),
            r.GetProperty("businessId").ValueKind == JsonValueKind.Null ? null : r.GetProperty("businessId").GetString(),
            r.GetProperty("code").GetString()!));

    [Theory]
    [InlineData(ApplicationStage.Screening, "PointsToClarify", "sena@acme.test")]
    [InlineData(ApplicationStage.Interview, "InterviewPositive", "mert@acme.test")]
    [InlineData(ApplicationStage.Offer, "Other", "sena@acme.test")]
    public async Task S0020_AC4_HR_moves_several_of_a_column_one_step_forward_and_each_gets_one_entry_with_the_bulk_reference(ApplicationStage from, string reason, string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string token = await install.TokenAsync(email);
        Guid position = await pipeline.OpenPositionAsync(token);
        List<Guid> ids = await InStageAsync(pipeline, token, position, from, 4);
        Guid[] ticked = [ids[3], ids[0], ids[2]];
        var untickedBefore = await pipeline.StateAsync(ids[1]);
        int entriesBefore = (await pipeline.EntriesAsync()).Count;
        install.Clock.Advance(TimeSpan.FromMinutes(5));

        ApiResult moved = await pipeline.MoveSeveralAsync(token, position, from.ToString(), await ItemsAsync(pipeline, token, ticked), reason, Note);

        moved.Status.ShouldBe(HttpStatusCode.OK, moved.Body);
        (moved.Json.GetProperty("moved").GetInt32(), moved.Json.GetProperty("stage").GetString()).ShouldBe((3, (from + 1).ToString()));
        Dictionary<string, int> columns = Columns(await pipeline.PipelineAsync(token, position));
        (columns.GetValueOrDefault(from.ToString()), columns.GetValueOrDefault((from + 1).ToString())).ShouldBe((1, 3));
        (await pipeline.StateAsync(ids[1])).ShouldBe(untickedBefore);
        List<AuditLogEntry> written = [.. (await pipeline.EntriesAsync()).Skip(entriesBefore)];
        written.Select(e => e.ApplicationId!.Value).ShouldBe([ids[0], ids[2], ids[3]]);
        written.ShouldAllBe(e => e.MoveReason.ToString() == reason && e.FromStage == from && e.ToStage == from + 1 && e.At == install.Clock.GetUtcNow());
        written.Select(e => e.BulkMoveId).Distinct().ShouldHaveSingleItem().ShouldNotBeNull();
        List<AuditRationale> notes = [.. (await pipeline.RationalesAsync()).Where(r => written.Any(e => e.Id == r.AuditEntryId))];
        notes.Count.ShouldBe(3);
        notes.ShouldAllBe(n => n.Text == Note);
        JsonElement line = (await pipeline.GetAsync(token, ticked[0])).Json.GetProperty("history").EnumerateArray().Last();
        (line.GetProperty("moveReason").GetString(), line.GetProperty("batchSize").GetInt32(), line.GetProperty("rationale").GetString()).ShouldBe((reason, 3, Note));
    }

    [Fact]
    public async Task S0020_AC4_fifty_move_in_one_batch_one_moves_alone_and_without_a_note_no_note_row_is_written()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        List<Guid> ids = await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 52);

        ApiResult fifty = await pipeline.MoveSeveralAsync(sena, position, "Screening", await ItemsAsync(pipeline, sena, ids.Take(50)), "MeetsMustHaves");
        ApiResult one = await pipeline.MoveSeveralAsync(sena, position, "Screening", await ItemsAsync(pipeline, sena, [ids[50]]), "MeetsMustHaves", "   ");

        fifty.Status.ShouldBe(HttpStatusCode.OK, fifty.Body);
        one.Status.ShouldBe(HttpStatusCode.OK, one.Body);
        Columns(await pipeline.PipelineAsync(sena, position)).ShouldBe(new Dictionary<string, int> { ["Interview"] = 51, ["Screening"] = 1 });
        List<AuditLogEntry> entries = await pipeline.EntriesAsync();
        entries.Count.ShouldBe(51);
        entries.Take(50).Select(e => e.ApplicationId!.Value).ShouldBe(ids.Take(50));
        entries.GroupBy(e => e.BulkMoveId).Select(g => g.Count()).ShouldBe([50, 1], ignoreOrder: true);
        (await pipeline.RationalesAsync()).ShouldBeEmpty();
        (await pipeline.GetAsync(sena, ids[50])).Json.GetProperty("history")[1].GetProperty("batchSize").GetInt32().ShouldBe(1);
    }

    [Theory]
    [InlineData(0, "items", "applications.bulk-size")]
    [InlineData(51, "items", "applications.bulk-size")]
    [InlineData(-1, "items", "applications.bulk-duplicate")]
    [InlineData(-2, "reason", "applications.reason-not-allowed")]
    [InlineData(-3, "note", "applications.note-required")]
    [InlineData(-4, "fromStage", "applications.stage-invalid")]
    public async Task S0020_AC5_an_empty_oversized_or_duplicate_batch_a_foreign_reason_or_Other_without_a_note_is_refused_whole(int count, string field, string code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        List<Guid> ids = await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 2);
        List<(Guid Id, uint Version)> items = await ItemsAsync(pipeline, sena, ids);
        (string from, IEnumerable<(Guid, uint)> sent, string reason) = count switch
        {
            0 => ("Screening", Array.Empty<(Guid, uint)>(), "MeetsMustHaves"),
            51 => ("Screening", Enumerable.Range(0, 51).Select(_ => (Guid.NewGuid(), 1u)), "MeetsMustHaves"),
            -1 => ("Screening", (IEnumerable<(Guid, uint)>)[items[0], items[1], items[0]], "MeetsMustHaves"),
            -2 => ("Screening", items, "OfferAccepted"),
            -3 => ("Screening", items, "Other"),
            _ => ("Outcome", items, "OfferAccepted"),
        };

        ApiResult refused = await pipeline.MoveSeveralAsync(sena, position, from, sent, reason, count == -3 ? "  " : null);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"), refused.Body);
        refused.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()).ShouldBe([code]);
        Columns(await pipeline.PipelineAsync(sena, position)).ShouldBe(new Dictionary<string, int> { ["Screening"] = 2 });
        (await pipeline.EntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0020_AC5_any_application_that_cannot_move_refuses_the_batch_whole_and_each_is_listed_masked()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid otherPosition = await pipeline.OpenPositionAsync(sena);
        string tomorrow = CandidateApi.Iso(pipeline.Candidates.Today.AddDays(1));
        string inTwoDays = CandidateApi.Iso(pipeline.Candidates.Today.AddDays(2));
        List<Guid> fine = await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 2, "f");
        Guid archived = (await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 1, "a"))[0];
        await pipeline.ArchivedAsync(sena, archived);
        Guid inInterview = (await InStageAsync(pipeline, sena, position, ApplicationStage.Interview, 1, "i"))[0];
        Guid ended = (await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 1, "e", tomorrow))[0];
        Guid endsToday = (await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 1, "t", inTwoDays))[0];
        Guid stale = (await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 1, "s"))[0];
        Guid foreignPosition = (await InStageAsync(pipeline, sena, otherPosition, ApplicationStage.Screening, 1, "o"))[0];
        Guid globexPosition = await new PipelineApi(install).OpenPositionAsync(gizem, install.GlobexHiringManager.Id);
        Guid globex = await pipeline.ApplicationAsync(gizem, globexPosition, fullName: "Globex Person", email: "g@example.test");
        Guid unknown = Guid.NewGuid();
        install.Clock.Advance(TimeSpan.FromDays(2));
        sena = await install.TokenAsync("sena@acme.test");
        Guid[] all = [fine[0], archived, inInterview, ended, endsToday, stale, foreignPosition, globex, unknown, fine[1]];
        var states = new Dictionary<Guid, object>();
        foreach (Guid id in all.Where(i => i != globex && i != unknown))
        {
            states[id] = await pipeline.StateAsync(id);
        }

        List<(Guid Id, uint Version)> items = await ItemsAsync(pipeline, sena, all.Where(i => i != globex && i != unknown));
        items.Insert(7, (globex, 1));
        items.Insert(8, (unknown, 1));
        items[5] = (stale, items[5].Version - 1);
        int entries = (await pipeline.EntriesAsync()).Count;

        ApiResult refused = await pipeline.MoveSeveralAsync(sena, position, "Screening", items, "MeetsMustHaves", Note);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "applications.bulk-refused"), refused.Body);
        var businessIds = new Dictionary<Guid, string>();
        foreach (Guid id in states.Keys)
        {
            businessIds[id] = (await pipeline.GetAsync(sena, id)).Json.GetProperty("candidateBusinessId").GetString()!;
        }

        string Bid(Guid id) => businessIds[id];
        Refused(refused).ShouldBe(
        [
            (archived, Bid(archived), "applications.archived"),
            (inInterview, Bid(inInterview), "applications.not-in-stage"),
            (ended, Bid(ended), "applications.retention-ended"),
            (stale, Bid(stale), "applications.changed"),
            (foreignPosition, Bid(foreignPosition), "applications.other-position"),
            (globex, null, "applications.not-found"),
            (unknown, null, "applications.not-found"),
        ]);
        refused.Body.ShouldNotContain("Globex Person");
        refused.Body.ShouldNotContain(Note);
        foreach ((Guid id, object state) in states)
        {
            (await pipeline.StateAsync(id)).ShouldBe(state);
        }

        (await pipeline.EntriesAsync()).Count.ShouldBe(entries);

        // Unticking the refused ones moves the rest, the one whose retention ends today included.
        ApiResult moved = await pipeline.MoveSeveralAsync(sena, position, "Screening", await ItemsAsync(pipeline, sena, [fine[0], endsToday, fine[1]]), "MeetsMustHaves");
        moved.Status.ShouldBe(HttpStatusCode.OK, moved.Body);
        (await pipeline.StateAsync(endsToday)).Stage.ShouldBe(ApplicationStage.Interview);
    }

    [Fact]
    public async Task S0020_AC6_a_single_move_and_a_bulk_move_at_the_same_moment_exactly_one_takes_effect_on_the_application()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        List<Guid> ids = await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 2);
        List<(Guid Id, uint Version)> items = await ItemsAsync(pipeline, sena, ids);
        Task<ApiResult> single, bulk;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM applications WHERE id = {ids[0]} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            single = pipeline.MoveAsync(mert, ids[0], "Interview", items[0].Version, null, "MeetsMustHaves");
            bulk = pipeline.MoveSeveralAsync(sena, position, "Screening", items, "PointsToClarify");
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (single.IsCompleted || bulk.IsCompleted).ShouldBeFalse("both wait for the held application row");
            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both were seen waiting");
        ApiResult[] answers = await Task.WhenAll(single, bulk).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        List<AuditLogEntry> entries = await pipeline.EntriesAsync();
        entries.Count(e => e.ApplicationId == ids[0]).ShouldBe(1);
        if (answers[0].Status == HttpStatusCode.OK)
        {
            // The single move won: the whole batch is refused with "changed meanwhile" for that application.
            Refused(answers[1]).Select(r => (r.Id, r.Code)).ShouldBe([(ids[0], "applications.changed")]);
            entries.Count.ShouldBe(1);
            (await pipeline.StateAsync(ids[1])).Stage.ShouldBe(ApplicationStage.Screening);
        }
        else
        {
            answers[0].Code.ShouldBe("applications.changed");
            entries.Count.ShouldBe(2);
        }
    }

    [Fact]
    public async Task S0020_AC6_two_bulk_moves_over_overlapping_applications_one_succeeds_whole_the_other_is_refused_whole_and_none_deadlocks()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        List<Guid> ids = [.. (await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 4)).Order()];
        Dictionary<Guid, uint> versions = (await ItemsAsync(pipeline, sena, ids)).ToDictionary(i => i.Id, i => i.Version);

        // In request order the two batches cross: one names the lowest id first, the other the highest; both need ids[1].
        (Guid, uint)[] first = [(ids[3], versions[ids[3]]), (ids[1], versions[ids[1]]), (ids[0], versions[ids[0]])];
        (Guid, uint)[] second = [(ids[0], versions[ids[0]]), (ids[2], versions[ids[2]]), (ids[1], versions[ids[1]]), (ids[3], versions[ids[3]])];
        Task<ApiResult> one, other;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM applications WHERE id = {ids[0]} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            one = pipeline.MoveSeveralAsync(sena, position, "Screening", first, "MeetsMustHaves");
            other = pipeline.MoveSeveralAsync(mert, position, "Screening", second, "PointsToClarify");
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (one.IsCompleted || other.IsCompleted).ShouldBeFalse("both batches wait for the held row");
            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both batches were seen waiting");
        ApiResult[] answers = await Task.WhenAll(one, other).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        ApiResult won = answers.Single(a => a.Status == HttpStatusCode.OK);
        ApiResult lost = answers.Single(a => a.Status == HttpStatusCode.Conflict);
        lost.Code.ShouldBe("applications.bulk-refused");
        Refused(lost).ShouldAllBe(r => r.Code == "applications.changed");
        List<AuditLogEntry> entries = await pipeline.EntriesAsync();
        entries.Count.ShouldBe(won.Json.GetProperty("moved").GetInt32());
        entries.Select(e => e.BulkMoveId).Distinct().ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("hilal@acme.test")]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task S0020_AC7_a_Hiring_Manager_an_Administrator_and_an_Employee_are_refused_a_bulk_move_and_nothing_changes(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena, install.Hilal.Id);
        List<Guid> ids = await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 2);
        string token = await install.TokenAsync(email);

        ApiResult[] answers =
        [
            await pipeline.MoveSeveralAsync(token, position, "Screening", await ItemsAsync(pipeline, sena, ids), "MeetsMustHaves"),
            await pipeline.MoveSeveralAsync(token, position, null, null, null), // refused before any validation
            await pipeline.MoveAsync(token, ids[0], "Interview", await pipeline.VersionAsync(sena, ids[0]), null, "MeetsMustHaves"),
        ];

        answers.ShouldAllBe(a => a.Status == HttpStatusCode.Forbidden);
        Columns(await pipeline.PipelineAsync(sena, position)).ShouldBe(new Dictionary<string, int> { ["Screening"] = 2 });
        (await pipeline.EntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0020_AC7_another_organizations_HR_gets_every_id_as_not_found_and_nothing_changes()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        List<Guid> ids = await InStageAsync(pipeline, sena, position, ApplicationStage.Screening, 2);

        ApiResult refused = await pipeline.MoveSeveralAsync(gizem, position, "Screening", await ItemsAsync(pipeline, sena, ids), "MeetsMustHaves");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "applications.bulk-refused"));
        Refused(refused).ShouldBe(ids.Select(id => (id, (string?)null, "applications.not-found")));
        // No candidate business id (A-NNNN), matched case-sensitively: the body's GUIDs and traceId are lower-case hex,
        // in which a case-insensitive "A-0" turned up by chance (plan 0021, VERIFY round 1, F-2).
        Regex.IsMatch(refused.Body, @"\bA-\d{4,}\b").ShouldBeFalse(refused.Body);
        (await pipeline.EntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0020_AC7_no_answer_or_log_line_of_a_bulk_move_holds_a_name_e_mail_phone_or_note_and_the_Hiring_Manager_reads_the_batch_line()
    {
        var logs = new CapturingLoggerProvider();
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation(), logs);
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena, install.Hilal.Id);
        Guid foreign = await pipeline.OpenPositionAsync(sena, install.Oya.Id);
        Guid id = await pipeline.ApplicationAsync(sena, position, fullName: "Zümrüt Gizlisoy", email: "zumrut.gizlisoy@private.test", phone: "+90 532 987 65 43");
        Guid other = await pipeline.ApplicationAsync(sena, position, fullName: "Second Person", email: "second@private.test");
        Guid foreignApplication = await pipeline.ApplicationAsync(sena, foreign, fullName: "Third Person", email: "third@private.test");
        await pipeline.MoveSeveralAsync(sena, foreign, "Screening", await ItemsAsync(pipeline, sena, [foreignApplication]), "MeetsMustHaves", Note);
        var answers = new List<(string What, ApiResult Answer)>
        {
            ("refused batch", await pipeline.MoveSeveralAsync(sena, position, "Screening", [(id, 1), (other, 1)], "MeetsMustHaves", Note)),
            ("batch", await pipeline.MoveSeveralAsync(sena, position, "Screening", await ItemsAsync(pipeline, sena, [id, other]), "MeetsMustHaves", Note)),
            ("pipeline for HR", await pipeline.PipelineAsync(sena, position)),
            ("pipeline for the Hiring Manager", await pipeline.PipelineAsync(hilal, position)),
            ("application for the Hiring Manager", await pipeline.GetAsync(hilal, id)),
            ("hiring manager's refused batch", await pipeline.MoveSeveralAsync(hilal, position, "Interview", [(id, 1)], "InterviewPositive", Note)),
        };

        foreach ((string what, ApiResult answer) in answers)
        {
            foreach (string secret in new[] { "Zümrüt", "Gizlisoy", "private.test", "987 65 43", "Second Person" })
            {
                System.Text.RegularExpressions.Regex.Unescape(answer.Body).Contains(secret, StringComparison.OrdinalIgnoreCase).ShouldBeFalse($"{what} holds {secret}");
            }
        }

        JsonElement line = answers.Single(a => a.What == "application for the Hiring Manager").Answer.Json.GetProperty("history")[1];
        (line.GetProperty("moveReason").GetString(), line.GetProperty("batchSize").GetInt32(), line.GetProperty("rationale").GetString()).ShouldBe(("MeetsMustHaves", 2, Note));
        (await pipeline.GetAsync(hilal, foreignApplication)).Code.ShouldBe("not-found");
        string[] lines = [.. logs.Lines];
        lines.ShouldContain(l => l.Contains("Bulk move", StringComparison.Ordinal) && l.Contains("2 applications Screening -> Interview", StringComparison.Ordinal));
        foreach (string secret in new[] { "Zümrüt", "Gizlisoy", "private.test", "Note-Bx41" })
        {
            lines.Where(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty($"no log line holds {secret}");
        }
    }

    private static async Task<int> AwaitWaitersAsync(string connectionString, int expected)
    {
        int seen = 0;
        for (int attempt = 0; attempt < 150 && seen < expected; attempt++)
        {
            seen = await PositionPersistenceTests.LockWaitersAsync(connectionString);
            if (seen < expected)
            {
                await Task.Delay(100, Ct);
            }
        }

        return seen;
    }
}
