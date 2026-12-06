using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0011, AC-1 to AC-4, AC-6 and AC-8 through the API on PostgreSQL: moves forward and back, archive and restore,
/// their refusals with nothing changed, the pipeline's columns and order, the history, and one entry per success.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ApplicationDecisionEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static string[] Actions(JsonElement view) =>
        [.. view.GetProperty("history").EnumerateArray().Select(h => $"{h.GetProperty("action").GetString()} {h.GetProperty("fromStage").GetString()}>{h.GetProperty("toStage").GetString()}")];

    [Theory]
    [InlineData("sena@acme.test", "Sena Specialist")]
    [InlineData("mert@acme.test", "Mert Manager")]
    public async Task AC1_HR_moves_an_application_through_every_stage_and_back_and_its_history_shows_each_move_as_written(string email, string actor)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string token = await install.TokenAsync(email);
        Guid position = await pipeline.OpenPositionAsync(token);
        Guid id = await pipeline.ApplicationAsync(token, position);
        const string Markup = "<b>Not bold</b> & <script>alert(1)</script>\nSecond line\r\nThird line";
        JsonElement view = default;

        foreach (ApplicationStage to in new[] { ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Outcome, ApplicationStage.Offer })
        {
            install.Clock.Advance(TimeSpan.FromMinutes(1));
            view = await pipeline.MovedAsync(token, id, to, to == ApplicationStage.Offer ? Markup : $"Moved to {to} after review.");
            view.GetProperty("stage").GetString().ShouldBe(to.ToString());
            (await pipeline.PipelineAsync(token, position)).Json.GetProperty("applications").EnumerateArray().Single().GetProperty("stage").GetString().ShouldBe(to.ToString());
        }

        Actions(view).ShouldBe(["Added >Screening", "Moved Screening>Interview", "Moved Interview>Offer", "Moved Offer>Outcome", "Moved Outcome>Offer"]);
        JsonElement last = view.GetProperty("history")[4];
        last.GetProperty("rationale").GetString().ShouldBe(Markup); // decoded: the JSON escapes < and >, the value is exact
        last.GetProperty("actorName").GetString().ShouldBe(actor);
        last.GetProperty("at").GetDateTimeOffset().ShouldBe(install.Clock.GetUtcNow());
        view.GetProperty("history")[1].GetProperty("rationale").GetString().ShouldBe("Moved to Interview after review.");
        (await pipeline.EntriesAsync()).Count.ShouldBe(4);
        (await pipeline.GetAsync(token, id)).Json.GetProperty("history").GetArrayLength().ShouldBe(5);
    }

    [Fact]
    public async Task AC1_a_move_works_on_an_application_of_a_closed_position()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid id = await pipeline.ApplicationAsync(sena, position);
        (await install.Positions.ChangeStatusAsync(sena, position, "close", await install.Positions.VersionAsync(sena, position))).Status.ShouldBe(HttpStatusCode.OK);

        (await pipeline.MovedAsync(sena, id, ApplicationStage.Interview)).GetProperty("stage").GetString().ShouldBe("Interview");
    }

    [Theory]
    [InlineData("Offer", "applications.stage-transition")]
    [InlineData("Screening", "applications.stage-transition")]
    [InlineData("Hired", "validation")]
    [InlineData("", "validation")]
    public async Task AC2_a_refused_move_answers_its_reason_and_changes_neither_the_stage_the_history_nor_the_log(string toStage, string code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        var before = await pipeline.StateAsync(id);

        ApiResult refused = await pipeline.MoveAsync(sena, id, toStage, await pipeline.VersionAsync(sena, id));

        refused.Code.ShouldBe(code);
        refused.Status.ShouldBe(code == "validation" ? HttpStatusCode.BadRequest : HttpStatusCode.Conflict);
        (await pipeline.StateAsync(id)).ShouldBe(before);
        (await pipeline.EntriesAsync()).ShouldBeEmpty();
        (await pipeline.GetAsync(sena, id)).Json.GetProperty("history").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task AC2_back_from_Screening_forward_from_Outcome_and_moves_of_an_archived_application_are_refused()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid screening = await pipeline.ApplicationAsync(sena, position, fullName: "First Person", email: "first@example.test");
        Guid outcome = await pipeline.ApplicationAsync(sena, position, fullName: "Second Person", email: "second@example.test");
        Guid archived = await pipeline.ApplicationAsync(sena, position, fullName: "Third Person", email: "third@example.test");
        foreach (ApplicationStage to in new[] { ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Outcome })
        {
            await pipeline.MovedAsync(sena, outcome, to);
        }

        await pipeline.ArchivedAsync(sena, archived);
        int entries = (await pipeline.EntriesAsync()).Count;

        // Before Screening and past Outcome are not stages at all: the field refuses them.
        (await pipeline.MoveAsync(sena, outcome, "Outcome", await pipeline.VersionAsync(sena, outcome))).Code.ShouldBe("applications.stage-transition");
        (await pipeline.MoveAsync(sena, screening, "Screening", await pipeline.VersionAsync(sena, screening))).Code.ShouldBe("applications.stage-transition");
        (await pipeline.MoveAsync(sena, archived, "Interview", await pipeline.VersionAsync(sena, archived))).Code.ShouldBe("applications.archived");
        (await pipeline.EntriesAsync()).Count.ShouldBe(entries);
        (await pipeline.StoredAsync(archived)).Stage.ShouldBe(ApplicationStage.Screening);
    }

    [Theory]
    [InlineData(9, "applications.rationale-too-short")]
    [InlineData(1001, "applications.rationale-too-long")]
    [InlineData(0, "validation.required")]
    public async Task AC2_a_rationale_out_of_bounds_is_refused_at_its_field_without_echoing_it(int length, string code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        string rationale = "   " + new string('q', length) + "   ";

        // Spec 0020: the written rationale's rule now belongs to a step back (a forward move's note is optional; its
        // bounds: S0020 tests), so the refusal is proven on a step back from Interview.
        await pipeline.MovedAsync(sena, id, ApplicationStage.Interview);
        int before = (await pipeline.EntriesAsync()).Count;
        ApiResult refused = await pipeline.MoveAsync(sena, id, "Screening", await pipeline.VersionAsync(sena, id), rationale, reason: null);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"));
        refused.Json.GetProperty("errors").GetProperty("rationale").EnumerateArray().Select(e => e.GetString()).ShouldBe([code]);
        if (length > 0)
        {
            refused.Body.ShouldNotContain(new string('q', length));
        }

        (await pipeline.EntriesAsync()).Count.ShouldBe(before);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public async Task AC2_a_rationale_of_10_or_1000_characters_after_trimming_is_accepted(int length)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));

        await pipeline.MovedAsync(sena, id, ApplicationStage.Interview, "  " + new string('ç', length) + "\n");

        (await pipeline.RationalesAsync()).ShouldHaveSingleItem().Text.ShouldBe(new string('ç', length));
    }

    /// <summary>
    /// Review round 1, M-1: a character is a code point, as the database's <c>char_length</c> counts it. Nine with an
    /// emoji (twelve UTF-16 units) is refused at the field, never a 500 from the check; ten, and a thousand emoji
    /// (two thousand units), are saved.
    /// </summary>
    [Theory]
    [InlineData("Uygun 👍👍👍", "applications.rationale-too-short")]
    [InlineData(" Uygun! 👍👍👍\n", null)]
    [InlineData("thousand", null)]
    public async Task AC2_a_rationale_is_counted_in_characters_as_the_database_counts_them(string rationale, string? code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        if (rationale == "thousand")
        {
            rationale = string.Concat(Enumerable.Repeat("👍", 1000));
        }

        ApiResult answer = await pipeline.MoveAsync(sena, id, "Interview", await pipeline.VersionAsync(sena, id), rationale);

        if (code is null)
        {
            answer.Status.ShouldBe(HttpStatusCode.OK, answer.Body);
            (await pipeline.RationalesAsync()).ShouldHaveSingleItem().Text.ShouldBe(rationale.Trim());
        }
        else
        {
            (answer.Status, answer.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"), answer.Body);
            answer.Json.GetProperty("errors").GetProperty("rationale").EnumerateArray().Select(e => e.GetString()).ShouldBe([code]);
            (await pipeline.EntriesAsync()).ShouldBeEmpty();
        }
    }

    /// <summary>
    /// Review round 1, L-1: the version a move answers is the version the application has now — a following read
    /// gives the same one, and a second move sent with it is saved (the screen keeps deciding without a reload).
    /// </summary>
    [Fact]
    public async Task AC5_the_version_a_move_answers_is_current_and_a_second_move_with_it_succeeds()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        uint loaded = await pipeline.VersionAsync(sena, id);

        ApiResult first = await pipeline.MoveAsync(sena, id, "Interview", loaded);
        first.Status.ShouldBe(HttpStatusCode.OK, first.Body);
        uint answered = first.Json.GetProperty("version").GetUInt32();

        answered.ShouldNotBe(loaded);
        (await pipeline.VersionAsync(sena, id)).ShouldBe(answered);
        ApiResult second = await pipeline.MoveAsync(sena, id, "Offer", answered);
        second.Status.ShouldBe(HttpStatusCode.OK, second.Body);
        second.Json.GetProperty("stage").GetString().ShouldBe("Offer");
        (await pipeline.EntriesAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC2_a_retention_end_of_today_allows_a_move_and_one_of_yesterday_refuses_moves_and_restores_but_not_an_archive()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        // Intake takes a retention end after today only (spec 0010): tomorrow, then the clock moves day by day.
        string tomorrow = CandidateApi.Iso(pipeline.Candidates.Today.AddDays(1));
        Guid id = await pipeline.ApplicationAsync(sena, position, retentionEndsOn: tomorrow);
        Guid other = await pipeline.ApplicationAsync(sena, position, fullName: "Other Person", email: "other@example.test", retentionEndsOn: tomorrow);
        install.Clock.Advance(TimeSpan.FromDays(1)); // the retention end is today: still allowed
        sena = await install.TokenAsync("sena@acme.test");
        await pipeline.MovedAsync(sena, id, ApplicationStage.Interview);
        await pipeline.ArchivedAsync(sena, other);

        install.Clock.Advance(TimeSpan.FromDays(1)); // the retention end was yesterday
        sena = await install.TokenAsync("sena@acme.test");
        var before = await pipeline.StateAsync(id);

        ApiResult move = await pipeline.MoveAsync(sena, id, "Offer", await pipeline.VersionAsync(sena, id));
        (move.Status, move.Code).ShouldBe((HttpStatusCode.Conflict, "applications.retention-ended"));
        (await pipeline.StateAsync(id)).ShouldBe(before);
        (await pipeline.RestoreAsync(sena, other, await pipeline.VersionAsync(sena, other))).Code.ShouldBe("applications.retention-ended");
        (await pipeline.GetAsync(sena, id)).Json.GetProperty("retentionEnded").GetBoolean().ShouldBeTrue();
        (await pipeline.EntriesAsync()).Count.ShouldBe(2);

        (await pipeline.ArchivedAsync(sena, id, ArchiveReason.PositionClosedOrFilled)).GetProperty("archived").GetBoolean().ShouldBeTrue();
        (await pipeline.EntriesAsync()).Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(ApplicationStage.Screening, ArchiveReason.DoesNotMeetCriteria)]
    [InlineData(ApplicationStage.Interview, ArchiveReason.CandidateWithdrew)]
    [InlineData(ApplicationStage.Offer, ArchiveReason.OfferDeclined)]
    [InlineData(ApplicationStage.Outcome, ArchiveReason.PositionClosedOrFilled)]
    [InlineData(ApplicationStage.Interview, ArchiveReason.NoResponse)]
    [InlineData(ApplicationStage.Screening, ArchiveReason.Other)]
    public async Task AC3_AC4_an_archived_application_leaves_the_columns_keeps_its_stage_and_a_restore_brings_it_back(ApplicationStage stage, ArchiveReason reason)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid id = await pipeline.ApplicationAsync(sena, position);
        for (ApplicationStage next = ApplicationStage.Interview; next <= stage; next++)
        {
            await pipeline.MovedAsync(sena, id, next);
        }

        install.Clock.Advance(TimeSpan.FromHours(1));
        sena = await install.TokenAsync("sena@acme.test"); // the access token lasts 15 minutes
        JsonElement archived = await pipeline.ArchivedAsync(sena, id, reason, "Archived after a call with the team.");

        (archived.GetProperty("stage").GetString(), archived.GetProperty("archived").GetBoolean(), archived.GetProperty("archiveReason").GetString())
            .ShouldBe((stage.ToString(), true, reason.ToString()));
        JsonElement card = (await pipeline.PipelineAsync(sena, position)).Json.GetProperty("applications").EnumerateArray().Single();
        (card.GetProperty("archived").GetBoolean(), card.GetProperty("stage").GetString(), card.GetProperty("archiveReason").GetString(), card.GetProperty("archivedAt").GetDateTimeOffset())
            .ShouldBe((true, stage.ToString(), reason.ToString(), install.Clock.GetUtcNow()));
        (await pipeline.ArchiveAsync(sena, id, "Other", await pipeline.VersionAsync(sena, id))).Code.ShouldBe("applications.archived");

        JsonElement restored = (await pipeline.RestoreAsync(sena, id, await pipeline.VersionAsync(sena, id), "Archived by mistake, restoring.")).Json;

        (restored.GetProperty("stage").GetString(), restored.GetProperty("archived").GetBoolean()).ShouldBe((stage.ToString(), false));
        Actions(restored)[^2..].ShouldBe([$"Archived {stage}>{stage}", $"Restored {stage}>{stage}"]);
        restored.GetProperty("history")[restored.GetProperty("history").GetArrayLength() - 2].GetProperty("archiveReason").GetString().ShouldBe(reason.ToString());
        (await pipeline.RestoreAsync(sena, id, await pipeline.VersionAsync(sena, id))).Code.ShouldBe("applications.not-archived");
        List<AuditLogEntry> entries = await pipeline.EntriesAsync();
        entries.Count.ShouldBe((int)stage + 2);
        entries[^2].ShouldSatisfyAllConditions(
            e => e.Action.ShouldBe(AuditAction.ApplicationArchived),
            e => e.ArchiveReason.ShouldBe(reason),
            e => (e.FromStage, e.ToStage).ShouldBe((stage, stage)));
    }

    [Theory]
    [InlineData("", "validation")]
    [InlineData("Rejected", "validation")]
    public async Task AC3_an_archive_without_a_reason_from_the_list_is_refused_at_its_field(string reason, string code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));

        ApiResult refused = await pipeline.ArchiveAsync(sena, id, reason, await pipeline.VersionAsync(sena, id));

        refused.Code.ShouldBe(code);
        refused.Json.GetProperty("errors").TryGetProperty("reason", out _).ShouldBeTrue();
        (await pipeline.StoredAsync(id)).IsArchived.ShouldBeFalse();
        (await pipeline.EntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC6_the_pipeline_lists_active_applications_oldest_first_and_archived_ones_with_their_reason_and_the_application_heading()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid[] ids = new Guid[4];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = await pipeline.ApplicationAsync(sena, position, fullName: $"Person {i}", email: $"p{i}@example.test");
            install.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        await pipeline.MovedAsync(sena, ids[1], ApplicationStage.Interview);
        await pipeline.MovedAsync(sena, ids[3], ApplicationStage.Interview);
        await pipeline.ArchivedAsync(sena, ids[2], ArchiveReason.NoResponse);

        JsonElement board = (await pipeline.PipelineAsync(sena, position)).Json;

        board.GetProperty("positionStatus").GetString().ShouldBe("Open");
        board.GetProperty("positionBusinessId").GetString().ShouldStartWith("POZ-");
        JsonElement[] cards = [.. board.GetProperty("applications").EnumerateArray()];
        cards.Select(c => c.GetProperty("id").GetGuid()).ShouldBe(ids);
        cards.Select(c => c.GetProperty("candidateBusinessId").GetString()).ShouldBe(["A-0001", "A-0002", "A-0003", "A-0004"]);
        cards.Where(c => !c.GetProperty("archived").GetBoolean()).GroupBy(c => c.GetProperty("stage").GetString()).ToDictionary(g => g.Key!, g => g.Count())
            .ShouldBe(new Dictionary<string, int> { ["Screening"] = 1, ["Interview"] = 2 }, ignoreOrder: true);

        JsonElement application = (await pipeline.GetAsync(sena, ids[0])).Json;
        (application.GetProperty("candidateBusinessId").GetString(), application.GetProperty("masked").GetBoolean(), application.GetProperty("positionId").GetGuid())
            .ShouldBe(("A-0001", true, position));
        application.GetProperty("history")[0].GetProperty("action").GetString().ShouldBe("Added");
    }
}
