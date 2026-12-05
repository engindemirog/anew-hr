using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Criteria;

/// <summary>
/// Spec 0009, AC-1 to AC-5 and AC-8 through the API on PostgreSQL: HR adds, edits, moves and removes a
/// draft's criteria; every refusal says why and changes nothing; each change writes exactly one record.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CriteriaEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static JsonElement[] CriteriaOf(ApiResult details) => [.. details.Json.GetProperty("criteria").EnumerateArray()];

    private static (string Text, string Type, string Note) Shown(JsonElement criterion) =>
        (criterion.GetProperty("text").GetString()!, criterion.GetProperty("type").GetString()!, criterion.GetProperty("note").GetString()!);

    [Theory]
    [InlineData("sena@acme.test")]
    [InlineData("mert@acme.test")]
    public async Task AC1_an_HR_specialist_and_an_HR_manager_add_a_criterion_and_it_appears_last_with_type_and_note(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string hr = await install.TokenAsync(email);
        Guid id = await install.Positions.CreatedAsync(hr);
        await install.Positions.WithCriteriaAsync(hr, id, "First");
        uint version = await install.Positions.VersionAsync(hr, id);

        ApiResult added = await install.Positions.AddCriterionAsync(hr, id, version, "  5+ years of backend ", "Preferred", "CV, experience section;\nreference call");

        added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        added.Json.GetProperty("version").GetUInt32().ShouldNotBe(version);
        CriteriaOf(added).Select(Shown).ShouldBe([("First", "Required", "CV, experience section"), ("5+ years of backend", "Preferred", "CV, experience section;\nreference call")]);
        CriteriaOf(await install.Positions.GetAsync(hr, id)).Select(Shown).ShouldBe(CriteriaOf(added).Select(Shown));
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC1_the_30th_criterion_is_accepted_and_a_31st_is_refused_with_limit_reached_and_nothing_changes()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        await install.Positions.WithCriteriaAsync(sena, id, [.. Enumerable.Range(1, 30).Select(i => $"Criterion {i}")]);
        uint version = await install.Positions.VersionAsync(sena, id);

        ApiResult refused = await install.Positions.AddCriterionAsync(sena, id, version, "Criterion 31");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "criteria.limit"));
        (await install.Positions.CriterionTextsAsync(sena, id)).Length.ShouldBe(30);
        (await install.Positions.VersionAsync(sena, id)).ShouldBe(version);
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(30);
    }

    public static TheoryData<string, string?, string?, string?, string, string> FieldRefusals => new()
    {
        { "empty text", "  ", "Required", "CV", "text", "validation.required" },
        { "201-character text", new string('t', 201), "Required", "CV", "text", "validation.too-long" },
        { "text with a line break", "Line one\nLine two", "Required", "CV", "text", "validation.single-line" },
        { "empty note", "Text", "Required", " \n ", "note", "validation.required" },
        { "501-character note", "Text", "Required", new string('n', 501), "note", "validation.too-long" },
        { "missing type", "Text", null, "CV", "type", "validation.required" },
        { "unknown type", "Text", "Mandatory", "CV", "type", "criteria.type-invalid" },
    };

    [Theory]
    [MemberData(nameof(FieldRefusals))]
    public async Task AC2_add_and_edit_are_refused_at_the_field_and_nothing_changes(string because, string? text, string? type, string? note, string field, string code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "Kept");
        uint version = await install.Positions.VersionAsync(sena, id);

        foreach (ApiResult refused in new[]
        {
            await install.Positions.AddCriterionAsync(sena, id, version, text, type, note),
            await install.Positions.EditCriterionAsync(sena, id, criteria[0], version, text, type, note),
        })
        {
            refused.Status.ShouldBe(HttpStatusCode.BadRequest, because);
            refused.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()).ShouldBe([code], because);
        }

        CriteriaOf(await install.Positions.GetAsync(sena, id)).Select(Shown).ShouldBe([("Kept", "Required", "CV, experience section")]);
        (await install.Positions.VersionAsync(sena, id)).ShouldBe(version);
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC2_the_longest_values_the_same_text_elsewhere_and_a_criterions_own_text_are_accepted()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid other = await install.Positions.CreatedAsync(sena);
        await install.Positions.WithCriteriaAsync(sena, other, "Backend experience");
        string text200 = new('t', 200), note500 = new('n', 500);

        ApiResult longest = await install.Positions.AddCriterionAsync(sena, id, await install.Positions.VersionAsync(sena, id), text200, "Required", note500);
        ApiResult elsewhere = await install.Positions.AddCriterionAsync(sena, id, longest.Json.GetProperty("version").GetUInt32(), "Backend experience");
        Guid own = CriteriaOf(elsewhere)[1].GetProperty("id").GetGuid();
        ApiResult ownText = await install.Positions.EditCriterionAsync(sena, id, own, elsewhere.Json.GetProperty("version").GetUInt32(), " BACKEND experience ", "Preferred", "Interview");

        longest.Status.ShouldBe(HttpStatusCode.OK, longest.Body);
        elsewhere.Status.ShouldBe(HttpStatusCode.OK, elsewhere.Body);
        ownText.Status.ShouldBe(HttpStatusCode.OK, ownText.Body);
        CriteriaOf(ownText).Select(Shown).ShouldBe([(text200, "Required", note500), ("BACKEND experience", "Preferred", "Interview")]);
    }

    /// <summary>
    /// Spec 0014, VERIFY round 2 Info-1 (amendment A-12): the limits count characters (code points), as the database's
    /// <c>varchar(200)</c>/<c>varchar(500)</c> do, not UTF-16 units — 200 astral characters (400 units) are a text, 201 are
    /// too long, through add and edit alike.
    /// </summary>
    [Fact]
    public async Task AC2_A12_add_and_edit_count_characters_200_astral_characters_are_saved_and_201_are_too_long()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        string text200 = string.Concat(Enumerable.Repeat("😀", 200)), text201 = text200 + "😀";
        string edited200 = string.Concat(Enumerable.Repeat("🚀", 200)), note500 = string.Concat(Enumerable.Repeat("📄", 500));

        ApiResult added = await install.Positions.AddCriterionAsync(sena, id, await install.Positions.VersionAsync(sena, id), text200, "Required", note500);
        added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        Guid criterion = CriteriaOf(added).ShouldHaveSingleItem().GetProperty("id").GetGuid();
        uint version = added.Json.GetProperty("version").GetUInt32();

        foreach (ApiResult refused in new[]
        {
            await install.Positions.AddCriterionAsync(sena, id, version, text201, "Required", "CV"),
            await install.Positions.EditCriterionAsync(sena, id, criterion, version, text201, "Required", "CV"),
        })
        {
            refused.Status.ShouldBe(HttpStatusCode.BadRequest, refused.Body);
            refused.Json.GetProperty("errors").GetProperty("text").EnumerateArray().Select(e => e.GetString()).ShouldBe(["validation.too-long"]);
        }

        (await install.Positions.VersionAsync(sena, id)).ShouldBe(version, "the refusals changed nothing");
        ApiResult edited = await install.Positions.EditCriterionAsync(sena, id, criterion, version, edited200, "Preferred", note500);

        edited.Status.ShouldBe(HttpStatusCode.OK, edited.Body);
        CriteriaOf(await install.Positions.GetAsync(sena, id)).Select(Shown).ShouldBe([(edited200, "Preferred", note500)]);
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(2, "one added, one edited; the refusals recorded nothing");
    }

    [Fact]
    public async Task AC2_the_same_text_twice_in_one_position_is_refused_at_the_text_ignoring_case_and_spaces()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "Backend experience", "Teamwork");
        uint version = await install.Positions.VersionAsync(sena, id);

        ApiResult added = await install.Positions.AddCriterionAsync(sena, id, version, "  backend EXPERIENCE ");
        ApiResult edited = await install.Positions.EditCriterionAsync(sena, id, criteria[1], version, "Backend experience");

        (added.Status, added.Code).ShouldBe((HttpStatusCode.Conflict, "criteria.duplicate"));
        (edited.Status, edited.Code).ShouldBe((HttpStatusCode.Conflict, "criteria.duplicate"));
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe(["Backend experience", "Teamwork"]);
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC3_HR_edits_text_type_and_note_and_the_details_show_the_new_values()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B");

        ApiResult edited = await install.Positions.EditCriterionAsync(sena, id, criteria[0], await install.Positions.VersionAsync(sena, id), "<b>A2</b>", "Preferred", "Line one\nLine two");

        edited.Status.ShouldBe(HttpStatusCode.OK, edited.Body);
        CriteriaOf(await install.Positions.GetAsync(sena, id)).Select(Shown).ShouldBe([("<b>A2</b>", "Preferred", "Line one\nLine two"), ("B", "Required", "CV, experience section")]);
        CriterionChangeRecord record = (await install.CriterionRecordsAsync(id)).Single(r => r.Kind == CriterionChangeKind.Edited);
        (record.CriterionId, record.ActorUserId, record.TypeBefore, record.TypeAfter, record.PlaceBefore, record.PlaceAfter)
            .ShouldBe((criteria[0], install.Specialist.Id, (CriterionType?)CriterionType.Required, (CriterionType?)CriterionType.Preferred, (int?)1, (int?)1));
    }

    [Fact]
    public async Task AC3_a_removed_criterion_leaves_the_list_with_no_gap_and_its_id_then_answers_not_found_to_every_request()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B", "C", "D");

        ApiResult removed = await install.Positions.RemoveCriterionAsync(sena, id, criteria[1], await install.Positions.VersionAsync(sena, id));

        removed.Status.ShouldBe(HttpStatusCode.OK, removed.Body);
        CriteriaOf(removed).Select(c => c.GetProperty("text").GetString()).ShouldBe(["A", "C", "D"]);
        (await install.StoredCriteriaAsync(id)).Where(c => !c.IsRemoved).OrderBy(c => c.SortOrder).Select(c => c.SortOrder).ShouldBe([1, 2, 3]);
        uint version = await install.Positions.VersionAsync(sena, id);
        foreach (ApiResult gone in new[]
        {
            await install.Positions.EditCriterionAsync(sena, id, criteria[1], version),
            await install.Positions.MoveCriterionAsync(sena, id, criteria[1], "up", version),
            await install.Positions.RemoveCriterionAsync(sena, id, criteria[1], version),
        })
        {
            (gone.Status, gone.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"));
        }

        (await install.Positions.VersionAsync(sena, id)).ShouldBe(version);
        (await install.CriterionRecordsAsync(id)).Count(r => r.Kind == CriterionChangeKind.Removed).ShouldBe(1);
    }

    [Fact]
    public async Task AC4_HR_moves_a_criterion_and_every_viewer_sees_the_new_order_and_the_ends_are_refused()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B", "C");

        ApiResult up = await install.Positions.MoveCriterionAsync(sena, id, criteria[2], "up", await install.Positions.VersionAsync(sena, id));
        ApiResult down = await install.Positions.MoveCriterionAsync(sena, id, criteria[0], "down", up.Json.GetProperty("version").GetUInt32());

        up.Status.ShouldBe(HttpStatusCode.OK, up.Body);
        down.Status.ShouldBe(HttpStatusCode.OK, down.Body);
        foreach (string viewer in new[] { sena, mert, hilal })
        {
            (await install.Positions.CriterionTextsAsync(viewer, id)).ShouldBe(["C", "A", "B"]);
        }

        uint version = down.Json.GetProperty("version").GetUInt32();
        ApiResult firstUp = await install.Positions.MoveCriterionAsync(sena, id, criteria[2], "up", version);
        ApiResult lastDown = await install.Positions.MoveCriterionAsync(sena, id, criteria[1], "down", version);
        ApiResult sideways = await install.Positions.MoveCriterionAsync(sena, id, criteria[0], "left", version);

        (firstUp.Status, firstUp.Code).ShouldBe((HttpStatusCode.Conflict, "criteria.cannot-move"));
        (lastDown.Status, lastDown.Code).ShouldBe((HttpStatusCode.Conflict, "criteria.cannot-move"));
        sideways.Status.ShouldBe(HttpStatusCode.BadRequest);
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe(["C", "A", "B"]);
        (await install.CriterionRecordsAsync(id)).Count(r => r.Kind == CriterionChangeKind.Moved).ShouldBe(2);
    }

    [Theory]
    [InlineData(PositionStatus.Open)]
    [InlineData(PositionStatus.Closed)]
    public async Task AC5_every_criteria_change_is_refused_on_an_open_and_on_a_closed_position(PositionStatus status)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B");
        (await install.Positions.ChangeStatusAsync(sena, id, status == PositionStatus.Open ? "open" : "close", await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);
        uint version = await install.Positions.VersionAsync(sena, id);

        foreach (ApiResult refused in new[]
        {
            await install.Positions.AddCriterionAsync(sena, id, version, "C"),
            await install.Positions.EditCriterionAsync(sena, id, criteria[0], version),
            await install.Positions.MoveCriterionAsync(sena, id, criteria[0], "down", version),
            await install.Positions.RemoveCriterionAsync(sena, id, criteria[0], version),
        })
        {
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.not-draft"));
        }

        CriteriaOf(await install.Positions.GetAsync(sena, id)).Select(c => c.GetProperty("text").GetString()).ShouldBe(["A", "B"]);
        (await install.Positions.VersionAsync(sena, id)).ShouldBe(version);
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC8_add_edit_move_and_remove_each_write_exactly_one_record_with_actor_time_position_criterion_kind_types_and_places()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid a = (await install.Positions.WithCriteriaAsync(sena, id, "A"))[0];

        DateTimeOffset at = install.Clock.GetUtcNow();
        ApiResult added = await install.Positions.AddCriterionAsync(mert, id, await install.Positions.VersionAsync(mert, id), "B", "Preferred");
        Guid b = CriteriaOf(added)[1].GetProperty("id").GetGuid();
        install.Clock.Advance(TimeSpan.FromMinutes(1));
        await install.Positions.EditCriterionAsync(mert, id, b, added.Json.GetProperty("version").GetUInt32(), "B2", "Required", "CV");
        install.Clock.Advance(TimeSpan.FromMinutes(1));
        await install.Positions.MoveCriterionAsync(mert, id, b, "up", await install.Positions.VersionAsync(mert, id));
        install.Clock.Advance(TimeSpan.FromMinutes(1));
        await install.Positions.RemoveCriterionAsync(mert, id, a, await install.Positions.VersionAsync(mert, id));

        List<CriterionChangeRecord> records = [.. (await install.CriterionRecordsAsync(id)).Where(r => r.ActorUserId == install.Manager.Id)];
        records.Select(r => (r.TenantId, r.PositionId, r.CriterionId, r.Kind, r.At, r.TypeBefore, r.TypeAfter, r.PlaceBefore, r.PlaceAfter)).ShouldBe(
        [
            (install.AcmeId, id, b, CriterionChangeKind.Added, at, null, CriterionType.Preferred, null, 2),
            (install.AcmeId, id, b, CriterionChangeKind.Edited, at.AddMinutes(1), CriterionType.Preferred, CriterionType.Required, 2, 2),
            (install.AcmeId, id, b, CriterionChangeKind.Moved, at.AddMinutes(2), CriterionType.Required, CriterionType.Required, 2, 1),
            (install.AcmeId, id, a, CriterionChangeKind.Removed, at.AddMinutes(3), CriterionType.Required, null, 2, null),
        ]);
    }

    [Fact]
    public async Task AC3_markup_in_text_and_note_is_stored_and_answered_as_written()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);

        ApiResult added = await install.Positions.AddCriterionAsync(sena, id, await install.Positions.VersionAsync(sena, id), "<script>alert(1)</script>", "Required", "<img src=x onerror=alert(1)>\n{{name}}");

        added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        Shown(CriteriaOf(await install.Positions.GetAsync(sena, id))[0]).ShouldBe(("<script>alert(1)</script>", "Required", "<img src=x onerror=alert(1)>\n{{name}}"));
    }
}
