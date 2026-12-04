using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Positions;

/// <summary>
/// Spec 0008 through the API on PostgreSQL: AC-1 (both HR roles create), AC-2 (a refused creation takes no
/// number), AC-3 (field limits and the hiring manager), AC-4 (the list), AC-5 (edit), AC-6 (status changes),
/// AC-9 (one record per change, none when refused), AC-10 (the posting text as written).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PositionsEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC1_an_HR_specialist_and_an_HR_manager_each_create_a_draft_with_the_next_business_id()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        int year = install.Year;

        ApiResult first = await install.Positions.CreateAsync(sena, title: "  Backend Developer ", unit: " Engineering ", hiringManagerId: install.Hilal.Id);
        ApiResult second = await install.Positions.CreateAsync(mert, title: "Designer", unit: "Product", hiringManagerId: null);

        first.Status.ShouldBe(HttpStatusCode.Created, first.Body);
        second.Status.ShouldBe(HttpStatusCode.Created, second.Body);
        first.Json.GetProperty("businessId").GetString().ShouldBe($"POZ-{year}-001");
        second.Json.GetProperty("businessId").GetString().ShouldBe($"POZ-{year}-002");
        ApiResult details = await install.Positions.GetAsync(mert, first.Json.GetProperty("id").GetGuid());
        details.Json.GetProperty("title").GetString().ShouldBe("Backend Developer");
        details.Json.GetProperty("unit").GetString().ShouldBe("Engineering");
        details.Json.GetProperty("status").GetString().ShouldBe("Draft");
        details.Json.GetProperty("hiringManager").GetProperty("fullName").GetString().ShouldBe("Hilal Hiring");
        details.Json.GetProperty("hiringManager").TryGetProperty("email", out _).ShouldBeFalse(); // data minimization
    }

    [Fact]
    public async Task AC2_a_refused_creation_takes_no_number()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");

        (await install.Positions.CreateAsync(sena, title: "")).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await install.Positions.CreateAsync(sena, hiringManagerId: install.Employee.Id)).Status.ShouldBe(HttpStatusCode.Conflict);

        ApiResult created = await install.Positions.CreateAsync(sena);
        created.Json.GetProperty("businessId").GetString().ShouldBe($"POZ-{install.Year}-001");
        (await install.RecordsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task AC2_a_business_id_collision_at_creation_is_a_server_error_not_changed_meanwhile()
    {
        // The counter and the table disagree (a position numbered outside the counter): a defect, not a user
        // conflict (review round 1, I-2). Nothing is created and nobody is told to reload.
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        var outsideTheCounter = Position.Create(
            Guid.CreateVersion7(), install.AcmeId, install.Year, 1, "Numbered elsewhere", "Engineering", null, string.Empty, install.Specialist.Id, install.Clock.GetUtcNow());
        await TestTenants.QueryAsync(install.Factory, c =>
        {
            c.Positions.Add(outsideTheCounter);
            return c.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        ApiResult collided = await install.Positions.CreateAsync(sena);

        collided.Status.ShouldBe(HttpStatusCode.InternalServerError, collided.Body);
        collided.Body.ShouldNotContain("positions.changed");
        (await install.PositionCountAsync()).ShouldBe(1);
        (await install.RecordsAsync()).ShouldBe(0);
    }

    public static TheoryData<string, string, string> FieldLimits => new()
    {
        { "title", "", "validation.required" },
        { "title", "   ", "validation.required" },
        { "title", new string('t', 151), "validation.too-long" },
        { "unit", "", "validation.required" },
        { "unit", new string('u', 101), "validation.too-long" },
        { "postingText", new string('p', 20_001), "validation.too-long" },
    };

    [Theory]
    [MemberData(nameof(FieldLimits))]
    public async Task AC3_create_and_edit_refuse_a_field_out_of_its_limits_at_the_field_and_change_nothing(string field, string value, string code)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid draft = await install.Positions.CreatedAsync(sena);
        uint version = await install.Positions.VersionAsync(sena, draft);
        string title = field == "title" ? value : "Data Engineer";
        string unit = field == "unit" ? value : "Data";
        string postingText = field == "postingText" ? value : "New text";

        ApiResult created = await install.Positions.CreateAsync(sena, title, unit, postingText: postingText);
        ApiResult edited = await install.Positions.EditAsync(sena, draft, version, title, unit, postingText: postingText);

        foreach (ApiResult refused in new[] { created, edited })
        {
            refused.Status.ShouldBe(HttpStatusCode.BadRequest);
            refused.Code.ShouldBe("validation");
            refused.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()).ShouldBe([code]);
        }

        (await install.PositionCountAsync()).ShouldBe(1);
        (await install.StoredAsync(draft)).Title.ShouldBe("Backend Developer");
        (await install.RecordsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task AC3_the_longest_title_unit_and_posting_text_are_accepted()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");

        ApiResult created = await install.Positions.CreateAsync(sena, new string('t', 150), new string('u', 100), postingText: new string('p', 20_000));

        created.Status.ShouldBe(HttpStatusCode.Created, created.Body);
        Position stored = await install.StoredAsync(created.Json.GetProperty("id").GetGuid());
        (stored.Title.Length, stored.Unit.Length, stored.PostingText.Length).ShouldBe((150, 100, 20_000));
    }

    public static TheoryData<string> IneligibleHiringManagers => ["another role", "deactivated", "another organization"];

    [Theory]
    [MemberData(nameof(IneligibleHiringManagers))]
    public async Task AC3_a_hiring_manager_who_is_not_an_active_hiring_manager_of_the_organization_is_refused(string who)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync("ada@acme.test");
        string sena = await install.TokenAsync("sena@acme.test");
        Guid ineligible = who switch
        {
            "another role" => install.Employee.Id,
            "deactivated" => install.Oya.Id,
            _ => install.GlobexHiringManager.Id,
        };
        if (who == "deactivated")
        {
            (await install.Auth.DeactivateAsync(ada, install.Oya.Id)).Status.ShouldBe(HttpStatusCode.NoContent);
        }

        Guid draft = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        uint version = await install.Positions.VersionAsync(sena, draft);

        ApiResult created = await install.Positions.CreateAsync(sena, hiringManagerId: ineligible);
        ApiResult edited = await install.Positions.EditAsync(sena, draft, version, hiringManagerId: ineligible);

        (created.Status, created.Code).ShouldBe((HttpStatusCode.Conflict, "positions.hiring-manager-invalid"));
        (edited.Status, edited.Code).ShouldBe((HttpStatusCode.Conflict, "positions.hiring-manager-invalid"));
        (await install.PositionCountAsync()).ShouldBe(1);
        Position stored = await install.StoredAsync(draft);
        (stored.Title, stored.HiringManagerUserId).ShouldBe(("Backend Developer", (Guid?)install.Hilal.Id));
        (await install.RecordsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task AC4_HR_lists_every_position_of_the_organization_newest_first_and_an_empty_organization_gets_none()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        (await install.Positions.ListAsync(sena)).Json.GetProperty("positions").GetArrayLength().ShouldBe(0);

        Guid first = await install.Positions.CreatedAsync(sena, install.Hilal.Id, title: "First");
        Guid second = await install.Positions.CreatedAsync(mert, title: "Second");
        await install.Positions.CreatedAsync(gizem, title: "Globex's");

        foreach (string hr in new[] { sena, mert })
        {
            JsonElement[] items = [.. (await install.Positions.ListAsync(hr)).Json.GetProperty("positions").EnumerateArray()];
            items.Select(p => p.GetProperty("id").GetGuid()).ShouldBe([second, first]);
            JsonElement item = items[1];
            item.GetProperty("businessId").GetString().ShouldEndWith("-001");
            item.GetProperty("title").GetString().ShouldBe("First");
            item.GetProperty("unit").GetString().ShouldBe("Engineering");
            item.GetProperty("status").GetString().ShouldBe("Draft");
            item.GetProperty("hiringManager").GetProperty("fullName").GetString().ShouldBe("Hilal Hiring");
            items[0].GetProperty("hiringManager").ValueKind.ShouldBe(JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task AC4_the_list_follows_the_business_number_even_when_creation_times_disagree()
    {
        // Parallel creators take their time before waiting on the counter, so a later number can carry an
        // earlier creation time (VERIFY round 1, L-1). Newest first means by (year, number), deterministically.
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid first = await install.Positions.CreatedAsync(sena, title: "First");
        Guid second = await install.Positions.CreatedAsync(sena, title: "Second");
        Guid third = await install.Positions.CreatedAsync(sena, title: "Third");
        DateTimeOffset now = install.Clock.GetUtcNow();
        await TestTenants.QueryAsync(install.Factory, async c =>
        {
            // Creation times in the reverse of number order: 001 latest, 003 earliest.
            foreach ((Guid id, int minutes) in new[] { (first, 30), (second, 20), (third, 10) })
            {
                await c.Positions.IgnoreQueryFilters().Where(p => p.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, now.AddMinutes(minutes)), TestContext.Current.CancellationToken);
            }

            return 0;
        });

        JsonElement[] items = [.. (await install.Positions.ListAsync(sena)).Json.GetProperty("positions").EnumerateArray()];

        items.Select(p => p.GetProperty("businessId").GetString()).ShouldBe(
            [$"POZ-{install.Year}-003", $"POZ-{install.Year}-002", $"POZ-{install.Year}-001"]);
    }

    [Fact]
    public async Task AC5_a_draft_is_edited_and_an_open_or_closed_position_is_not()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid draft = await install.Positions.CreatedAsync(sena);
        Guid open = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        Guid closed = await install.Positions.InStatusAsync(sena, PositionStatus.Closed);

        ApiResult edited = await install.Positions.EditAsync(sena, draft, await install.Positions.VersionAsync(sena, draft), " Data Engineer ", " Data ", install.Hilal.Id, "New text\n");

        edited.Status.ShouldBe(HttpStatusCode.OK, edited.Body);
        JsonElement details = (await install.Positions.GetAsync(sena, draft)).Json;
        details.GetProperty("title").GetString().ShouldBe("Data Engineer");
        details.GetProperty("unit").GetString().ShouldBe("Data");
        details.GetProperty("postingText").GetString().ShouldBe("New text\n");
        details.GetProperty("hiringManager").GetProperty("id").GetGuid().ShouldBe(install.Hilal.Id);
        details.GetProperty("version").GetUInt32().ShouldBe(edited.Json.GetProperty("version").GetUInt32());
        foreach (Guid notDraft in new[] { open, closed })
        {
            ApiResult refused = await install.Positions.EditAsync(sena, notDraft, await install.Positions.VersionAsync(sena, notDraft));
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.not-draft"));
            (await install.StoredAsync(notDraft)).Title.ShouldBe("Backend Developer");
        }
    }

    [Fact]
    public async Task AC6_and_AC9_open_close_and_reopen_work_and_each_writes_one_record()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        install.Clock.Advance(TimeSpan.FromMinutes(1)); // the installation's clock is fixed: each change happens later
        await install.Positions.EditAsync(sena, id, await install.Positions.VersionAsync(sena, id), postingText: "Edited text");

        foreach ((string change, string status) in new[] { ("open", "Open"), ("close", "Closed"), ("reopen", "Open") })
        {
            install.Clock.Advance(TimeSpan.FromMinutes(1));
            ApiResult changed = await install.Positions.ChangeStatusAsync(sena, id, change, await install.Positions.VersionAsync(sena, id));
            changed.Status.ShouldBe(HttpStatusCode.OK, $"{change}: {changed.Body}");
            (await install.Positions.GetAsync(sena, id)).Json.GetProperty("status").GetString().ShouldBe(status);
        }

        List<PositionChangeRecord> records = await install.RecordsOfAsync(id);
        records.Select(r => (r.Kind, r.OldStatus, r.NewStatus)).ShouldBe([
            (PositionChangeKind.Created, (PositionStatus?)null, PositionStatus.Draft),
            (PositionChangeKind.Edited, PositionStatus.Draft, PositionStatus.Draft),
            (PositionChangeKind.Opened, PositionStatus.Draft, PositionStatus.Open),
            (PositionChangeKind.Closed, PositionStatus.Open, PositionStatus.Closed),
            (PositionChangeKind.Reopened, PositionStatus.Closed, PositionStatus.Open),
        ]);
        records.ShouldAllBe(r => r.ActorUserId == install.Specialist.Id && r.TenantId == install.AcmeId);
        JsonElement details = (await install.Positions.GetAsync(sena, id)).Json;
        details.GetProperty("openedAt").ValueKind.ShouldBe(JsonValueKind.String);
        details.GetProperty("closedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task AC6_a_draft_closes_directly()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);

        (await install.Positions.ChangeStatusAsync(sena, id, "close", await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);

        (await install.StoredAsync(id)).Status.ShouldBe(PositionStatus.Closed);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n \t ")]
    public async Task AC6_opening_with_an_empty_posting_text_is_refused_with_its_reason(string postingText)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena, postingText: postingText);

        ApiResult refused = await install.Positions.ChangeStatusAsync(sena, id, "open", await install.Positions.VersionAsync(sena, id));

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.posting-text-required"));
        (await install.StoredAsync(id)).Status.ShouldBe(PositionStatus.Draft);
        (await install.RecordsAsync(id)).ShouldBe(1);
    }

    [Theory]
    [InlineData(PositionStatus.Open, "open")]
    [InlineData(PositionStatus.Closed, "open")]
    [InlineData(PositionStatus.Closed, "close")]
    [InlineData(PositionStatus.Draft, "reopen")]
    [InlineData(PositionStatus.Open, "reopen")]
    public async Task AC6_every_other_change_is_refused_and_writes_nothing(PositionStatus from, string change)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.InStatusAsync(sena, from);
        int records = await install.RecordsAsync(id);

        ApiResult refused = await install.Positions.ChangeStatusAsync(sena, id, change, await install.Positions.VersionAsync(sena, id));

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.transition"));
        (await install.StoredAsync(id)).Status.ShouldBe(from);
        (await install.RecordsAsync(id)).ShouldBe(records);
    }

    [Fact]
    public async Task AC10_the_posting_text_is_stored_and_answered_exactly_as_written()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        const string Text = "  <script>alert(1)</script>\n<b>bold?</b>\r\n\nİşe alım — ğüşıöç  ";

        Guid id = await install.Positions.CreatedAsync(sena, postingText: Text);

        (await install.Positions.GetAsync(sena, id)).Json.GetProperty("postingText").GetString().ShouldBe(Text);
    }

    [Fact]
    public async Task The_picker_lists_the_organizations_active_hiring_managers_by_name_only()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");

        JsonElement[] managers = [.. (await install.Positions.HiringManagersAsync(sena)).Json.GetProperty("hiringManagers").EnumerateArray()];

        managers.Select(m => m.GetProperty("fullName").GetString()).ShouldBe(["Hilal Hiring", "Oya Other"]);
        managers.ShouldAllBe(m => m.EnumerateObject().Select(p => p.Name).SequenceEqual(new[] { "id", "fullName" }));
    }
}
