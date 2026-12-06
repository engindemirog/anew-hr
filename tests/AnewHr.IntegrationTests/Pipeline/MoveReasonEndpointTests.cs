using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0020, AC-1 to AC-3 through the API on PostgreSQL: forward moves with each reason of each target, with and
/// without a note; the refusals at their field with nothing changed; a step back that refuses a reason.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MoveReasonEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Markup = "<b>Not bold</b> & <i>kept</i>\nSecond line of the note";

    private static IEnumerable<string?> Errors(ApiResult refused, string field) =>
        refused.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString());

    [Theory]
    [InlineData("sena@acme.test", "Sena Specialist")]
    [InlineData("mert@acme.test", "Mert Manager")]
    public async Task S0020_AC1_HR_moves_forward_with_every_reason_of_each_target_and_the_history_shows_reason_and_note(string email, string actor)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string token = await install.TokenAsync(email);
        Guid position = await pipeline.OpenPositionAsync(token);
        var ids = new Guid[3];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = await pipeline.ApplicationAsync(token, position, fullName: $"Person {i}", email: $"p{i}@example.test");
        }

        // Application i takes the i-th reason of every target; application 0 writes no note (Other is never first).
        foreach (ApplicationStage to in new[] { ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Outcome })
        {
            for (int i = 0; i < ids.Length; i++)
            {
                MoveReason reason = MoveReasons.For(to)[i];
                string? note = i == 0 ? null : Markup;
                install.Clock.Advance(TimeSpan.FromMinutes(1));
                ApiResult moved = await pipeline.MoveAsync(token, ids[i], to.ToString(), await pipeline.VersionAsync(token, ids[i]), note, reason.ToString());
                moved.Status.ShouldBe(HttpStatusCode.OK, moved.Body);
                moved.Json.GetProperty("stage").GetString().ShouldBe(to.ToString());
                JsonElement line = moved.Json.GetProperty("history")[(int)to];
                line.GetProperty("moveReason").GetString().ShouldBe(reason.ToString());
                line.GetProperty("actorName").GetString().ShouldBe(actor);
                line.GetProperty("at").GetDateTimeOffset().ShouldBe(install.Clock.GetUtcNow());
                line.GetProperty("batchSize").ValueKind.ShouldBe(JsonValueKind.Null);
                if (note is null)
                {
                    line.GetProperty("rationale").ValueKind.ShouldBe(JsonValueKind.Null);
                }
                else
                {
                    line.GetProperty("rationale").GetString().ShouldBe(Markup);
                }
            }
        }

        (await pipeline.PipelineAsync(token, position)).Json.GetProperty("applications").EnumerateArray().ShouldAllBe(a => a.GetProperty("stage").GetString() == "Outcome");
        List<AuditLogEntry> entries = await pipeline.EntriesAsync();
        entries.Count.ShouldBe(9);
        entries.Select(e => e.MoveReason!.Value).ShouldBe(Enum.GetValues<MoveReason>().Concat([MoveReason.Other, MoveReason.Other]), ignoreOrder: true);
        entries.ShouldAllBe(e => e.BulkMoveId == null);
        List<AuditRationale> notes = await pipeline.RationalesAsync();
        notes.Count.ShouldBe(6);
        notes.Select(n => n.AuditEntryId).ShouldBe(entries.Where(e => e.ApplicationId != ids[0]).Select(e => e.Id), ignoreOrder: true);
    }

    [Theory]
    [InlineData(null, "Strong on the must-haves.", "reason", "applications.reason-required")]
    [InlineData("Bogus", "Strong on the must-haves.", "reason", "applications.reason-invalid")]
    [InlineData("meetsMustHaves", "Strong on the must-haves.", "reason", "applications.reason-invalid")]
    [InlineData("OfferAccepted", "Strong on the must-haves.", "reason", "applications.reason-not-allowed")]
    [InlineData("Other", null, "rationale", "applications.note-required")]
    [InlineData("Other", "     \n  ", "rationale", "applications.note-required")]
    [InlineData("MeetsMustHaves", "123456789", "rationale", "applications.rationale-too-short")]
    [InlineData("MeetsMustHaves", "1001", "rationale", "applications.rationale-too-long")]
    public async Task S0020_AC2_a_forward_move_is_refused_at_its_field_and_nothing_changes(string? reason, string? note, string field, string code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        var before = await pipeline.StateAsync(id);
        note = note == "1001" ? new string('n', 1001) : note;

        ApiResult refused = await pipeline.MoveAsync(sena, id, "Interview", await pipeline.VersionAsync(sena, id), note, reason);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"), refused.Body);
        Errors(refused, field).ShouldBe([code]);
        (await pipeline.StateAsync(id)).ShouldBe(before);
        (await pipeline.EntriesAsync()).ShouldBeEmpty();
        (await pipeline.RationalesAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(1000, true)]
    [InlineData(0, false)]
    public async Task S0020_AC2_a_note_of_10_or_1000_is_kept_and_spaces_only_with_a_preset_reason_is_no_note(int length, bool kept)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));

        ApiResult moved = await pipeline.MoveAsync(sena, id, "Interview", await pipeline.VersionAsync(sena, id), "  " + new string('ş', length) + "  \n", "PointsToClarify");

        moved.Status.ShouldBe(HttpStatusCode.OK, moved.Body);
        (await pipeline.EntriesAsync()).ShouldHaveSingleItem().MoveReason.ShouldBe(MoveReason.PointsToClarify);
        if (kept)
        {
            (await pipeline.RationalesAsync()).ShouldHaveSingleItem().Text.ShouldBe(new string('ş', length));
        }
        else
        {
            (await pipeline.RationalesAsync()).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task S0020_AC3_a_step_back_carrying_a_reason_is_refused_and_without_one_keeps_its_written_rationale()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        await pipeline.MovedAsync(sena, id, ApplicationStage.Interview);
        var before = await pipeline.StateAsync(id);

        ApiResult refused = await pipeline.MoveAsync(sena, id, "Screening", await pipeline.VersionAsync(sena, id), PipelineApi.Rationale, "MeetsMustHaves");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"));
        Errors(refused, "reason").ShouldBe(["applications.reason-not-allowed"]);
        (await pipeline.StateAsync(id)).ShouldBe(before);
        (await pipeline.EntriesAsync()).Count.ShouldBe(1);

        JsonElement back = await pipeline.MovedAsync(sena, id, ApplicationStage.Screening, "Back to screening: the CV was misread.");
        back.GetProperty("history")[2].GetProperty("moveReason").ValueKind.ShouldBe(JsonValueKind.Null);
        back.GetProperty("history")[2].GetProperty("rationale").GetString().ShouldBe("Back to screening: the CV was misread.");
        (await pipeline.EntriesAsync())[^1].MoveReason.ShouldBeNull();
    }
}
