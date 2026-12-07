using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>Spec 0023, AC-3, AC-4 and AC-7: the two reads — fields, order, pages, markers, retention, not found, records.</summary>
[Trait("Category", "Integration")]
public sealed class IntegrationApiEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly string[] PositionFields = ["businessId", "title", "status", "openedOn", "closedOn"];
    private static readonly string[] ApplicationFields = ["candidateBusinessId", "stage", "status", "archiveReason", "appliedOn", "inStageSince", "archivedOn"];

    private static string[] Names(JsonElement item) => [.. item.EnumerateObject().Select(p => p.Name)];

    /// <summary>Follows the markers from the first page; answers every page's items.</summary>
    private static async Task<List<JsonElement[]>> WalkAsync(IntegrationInstall install, string path, string key, string? pageSize = null, Func<int, Task>? betweenPages = null)
    {
        var pages = new List<JsonElement[]>();
        string? next = null;
        do
        {
            string query = string.Join('&', new[] { pageSize is null ? null : $"pageSize={pageSize}", next is null ? null : $"after={next}" }.Where(q => q is not null));
            RawAnswer page = await install.KeyCallAsync(query.Length == 0 ? path : $"{path}?{query}", key);
            page.Status.ShouldBe(HttpStatusCode.OK, page.Body);
            pages.Add([.. page.Json.GetProperty("items").EnumerateArray()]);
            next = page.Json.GetProperty("next").ValueKind == JsonValueKind.Null ? null : page.Json.GetProperty("next").GetString();
            if (betweenPages is not null)
            {
                await betweenPages(pages.Count);
            }
        }
        while (next is not null);
        return pages;
    }

    [Fact]
    public async Task AC3_open_and_closed_positions_come_in_business_id_order_with_their_fields_only_in_pages_of_50_or_100()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string key) = await install.KeyAsync(permissions: ["ReadPositions"]);
        var positions = new List<Position>();
        for (int i = 0; i < 120; i++)
        {
            positions.Add(install.NewPosition(i % 3 == 0 ? PositionStatus.Closed : PositionStatus.Open, title: $"Rôle №{i} — \"quoted\""));
        }

        Position draft = install.NewPosition(PositionStatus.Draft);
        Position globex = install.NewPosition(PositionStatus.Open, install.Globex.Id);
        await install.SeedAsync([.. positions, draft, globex]);

        List<JsonElement[]> byDefault = await WalkAsync(install, "positions", key);
        byDefault.Select(p => p.Length).ShouldBe([50, 50, 20]);
        List<JsonElement[]> byHundred = await WalkAsync(install, "positions", key, "100");
        byHundred.Select(p => p.Length).ShouldBe([100, 20]);

        JsonElement[] all = [.. byDefault.SelectMany(p => p)];
        all.Select(p => p.GetProperty("businessId").GetString()).ShouldBe(positions.Select(p => p.BusinessId), "every position once, in business-id order");
        byHundred.SelectMany(p => p).Select(p => p.GetProperty("businessId").GetString()).ShouldBe(positions.Select(p => p.BusinessId));
        for (int i = 0; i < positions.Count; i++)
        {
            JsonElement item = all[i];
            Position position = positions[i];
            Names(item).ShouldBe(PositionFields, $"{position.BusinessId}: no other field");
            item.GetProperty("title").GetString().ShouldBe(position.Title, "as written");
            item.GetProperty("status").GetString().ShouldBe(position.Status.ToString());
            item.GetProperty("openedOn").GetString().ShouldBe(position.OpenedAt!.Value.UtcDateTime.ToString("yyyy-MM-dd"));
            item.GetProperty("closedOn").ValueKind.ShouldBe(position.ClosedAt is null ? JsonValueKind.Null : JsonValueKind.String);
            if (position.ClosedAt is { } closed)
            {
                item.GetProperty("closedOn").GetString().ShouldBe(closed.UtcDateTime.ToString("yyyy-MM-dd"));
            }
        }

        string body = string.Join(' ', all.Select(a => a.GetRawText()));
        body.ShouldNotContain(draft.BusinessId);
        body.ShouldNotContain("Engineering", customMessage: "no unit");
        body.ShouldNotContain("We are hiring", customMessage: "no posting text");
    }

    [Fact]
    public async Task AC3_a_page_size_of_0_or_101_a_malformed_marker_or_another_list_s_marker_is_refused_and_not_recorded()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string key) = await install.KeyAsync();
        Position open = install.NewPosition(PositionStatus.Open);
        Position other = install.NewPosition(PositionStatus.Open);
        Candidate candidate = install.NewCandidate();
        await install.SeedAsync(open, other, candidate);
        await install.SeedAsync(install.NewApplication(candidate, open), install.NewApplication(candidate, other));
        string applicationsMarker = (await install.KeyCallAsync($"positions/{open.BusinessId}/applications?pageSize=1", key)).Json.GetProperty("next").ValueKind == JsonValueKind.Null
            ? AnewHr.Application.Features.IntegrationApi.IntegrationCursor.ForApplication(open.BusinessId, install.Clock.GetUtcNow(), Guid.CreateVersion7())
            : throw new InvalidOperationException("one application: no next page");
        int records = (await install.CallRecordsAsync()).Count;

        foreach (string path in new[]
        {
            "positions?pageSize=0",
            "positions?pageSize=101",
            "positions?pageSize=ten",
            "positions?after=not-a-marker",
            $"positions?after={applicationsMarker}",
            $"positions/{open.BusinessId}/applications?pageSize=0",
            $"positions/{open.BusinessId}/applications?after={AnewHr.Application.Features.IntegrationApi.IntegrationCursor.ForPosition(2026, 1)}",
            $"positions/{other.BusinessId}/applications?after={applicationsMarker}",
        })
        {
            RawAnswer refused = await install.KeyCallAsync(path, key);
            refused.Status.ShouldBe(HttpStatusCode.BadRequest, path);
            refused.Body.ShouldNotContain("items", customMessage: path);
            refused.Header("Cache-Control").ShouldBe("no-store", path);
        }

        (await install.CallRecordsAsync()).Count.ShouldBe(records, "a refused call is not recorded");
    }

    [Fact]
    public async Task AC4_a_position_s_applications_come_oldest_first_masked_with_their_fields_only_and_retention_ended_ones_left_out()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string key) = await install.KeyAsync(permissions: ["ReadApplications"]);
        DateOnly today = DateOnly.FromDateTime(install.Clock.GetUtcNow().UtcDateTime);
        Position closed = install.NewPosition(PositionStatus.Closed);
        Candidate kept = install.NewCandidate(fullName: "Zeynep Örnek", email: "zeynep.ornek@example.test", phone: "+90 555 010 2030");
        Candidate endsToday = install.NewCandidate(retentionEndsOn: today);
        Candidate endedYesterday = install.NewCandidate(retentionEndsOn: today.AddDays(-1));
        Candidate archived = install.NewCandidate();
        await install.SeedAsync(closed, kept, endsToday, endedYesterday, archived);
        DateTimeOffset t0 = install.Clock.GetUtcNow().AddDays(-10);
        JobApplication a1 = install.NewApplication(kept, closed, t0);
        JobApplication a2 = install.NewApplication(endsToday, closed, t0.AddHours(1));
        JobApplication a3 = install.NewApplication(endedYesterday, closed, t0.AddHours(2));
        JobApplication a4 = install.NewApplication(archived, closed, t0.AddHours(3));
        a1.Move(ApplicationStage.Interview, MoveReason.MeetsMustHaves, t0.AddDays(2));
        a4.Archive(ArchiveReason.CandidateWithdrew, t0.AddDays(3));
        await install.SeedAsync(a1, a2, a3, a4);

        RawAnswer answer = await install.KeyCallAsync($"positions/{closed.BusinessId}/applications", key);
        answer.Status.ShouldBe(HttpStatusCode.OK, answer.Body);
        answer.Header("Cache-Control").ShouldBe("no-store");
        answer.Header("X-Content-Type-Options").ShouldBe("nosniff");
        JsonElement[] items = [.. answer.Json.GetProperty("items").EnumerateArray()];
        items.Select(i => i.GetProperty("candidateBusinessId").GetString()).ShouldBe([kept.BusinessId, endsToday.BusinessId, archived.BusinessId], "oldest first; the one whose retention ended yesterday is absent, today's is present");
        items.ShouldAllBe(i => Names(i).SequenceEqual(ApplicationFields));
        string Day(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd");

        (items[0].GetProperty("stage").GetString(), items[0].GetProperty("status").GetString(), items[0].GetProperty("archiveReason").ValueKind).ShouldBe(("Interview", "Active", JsonValueKind.Null));
        (items[0].GetProperty("appliedOn").GetString(), items[0].GetProperty("inStageSince").GetString(), items[0].GetProperty("archivedOn").ValueKind).ShouldBe((Day(t0), Day(t0.AddDays(2)), JsonValueKind.Null));
        (items[1].GetProperty("stage").GetString(), items[1].GetProperty("inStageSince").GetString()).ShouldBe(("Screening", Day(t0.AddHours(1))));
        (items[2].GetProperty("status").GetString(), items[2].GetProperty("archiveReason").GetString(), items[2].GetProperty("archivedOn").GetString()).ShouldBe(("Archived", "CandidateWithdrew", Day(t0.AddDays(3))));
        answer.Body.ShouldNotContain("Zeynep");
        answer.Body.ShouldNotContain("zeynep");
        answer.Body.ShouldNotContain("5550102030");
        answer.Body.ShouldNotContain(a1.Id.ToString());
        answer.Body.ShouldNotContain(closed.Id.ToString());
    }

    [Fact]
    public async Task AC4_walking_the_pages_while_applications_are_added_returns_every_earlier_one_once_and_the_new_ones_after()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string key) = await install.KeyAsync();
        Position open = install.NewPosition(PositionStatus.Open);
        await install.SeedAsync(open);
        var earlier = new List<Candidate>();
        for (int i = 0; i < 25; i++)
        {
            Candidate candidate = install.NewCandidate();
            earlier.Add(candidate);
            await install.SeedAsync(candidate, install.NewApplication(candidate, open, install.Clock.GetUtcNow().AddMinutes(-100 + i)));
        }

        var added = new List<Candidate>();
        List<JsonElement[]> pages = await WalkAsync(install, $"positions/{open.BusinessId}/applications", key, "10", async _ =>
        {
            for (int i = 0; i < 3; i++)
            {
                install.Clock.Advance(TimeSpan.FromSeconds(1));
                Candidate candidate = install.NewCandidate();
                added.Add(candidate);
                await install.SeedAsync(candidate, install.NewApplication(candidate, open));
            }
        });

        string[] walked = [.. pages.SelectMany(p => p).Select(i => i.GetProperty("candidateBusinessId").GetString()!)];
        walked.Distinct().Count().ShouldBe(walked.Length, "no application twice");
        walked.Take(25).ShouldBe(earlier.Select(c => c.BusinessId), "every earlier application once, in order");
        walked.Skip(25).ShouldBe(added.Take(walked.Length - 25).Select(c => c.BusinessId), "the new ones after them, in order");
    }

    [Fact]
    public async Task AC4_a_draft_an_unknown_and_another_organization_s_position_are_not_found_alike_and_not_recorded()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string key) = await install.KeyAsync();
        Position draft = install.NewPosition(PositionStatus.Draft);
        Position globex = install.NewPosition(PositionStatus.Open, install.Globex.Id);
        await install.SeedAsync(draft, globex);

        RawAnswer[] answers =
        [
            await install.KeyCallAsync($"positions/{draft.BusinessId}/applications", key),
            await install.KeyCallAsync("positions/POZ-2026-999/applications", key),
            await install.KeyCallAsync($"positions/{globex.BusinessId}/applications", key),
        ];
        answers.ShouldAllBe(a => a.Status == HttpStatusCode.NotFound);
        answers.Select(a => a.Body).Distinct().Count().ShouldBe(1, "alike");
        (await install.CallRecordsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC7_each_answered_call_appends_one_record_without_content_and_the_list_shows_last_used()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (Guid id, string key) = await install.KeyAsync();
        (Guid idle, _) = await install.KeyAsync("Idle");
        Position open = install.NewPosition(PositionStatus.Open);
        Candidate candidate = install.NewCandidate();
        await install.SeedAsync(open, candidate);
        await install.SeedAsync(install.NewApplication(candidate, open));
        install.Clock.Advance(TimeSpan.FromMinutes(1));
        DateTimeOffset first = install.Clock.GetUtcNow();
        (await install.KeyCallAsync("positions", key)).Status.ShouldBe(HttpStatusCode.OK);
        install.Clock.Advance(TimeSpan.FromMinutes(1));
        DateTimeOffset second = install.Clock.GetUtcNow();
        (await install.KeyCallAsync($"positions/{open.BusinessId}/applications", key)).Status.ShouldBe(HttpStatusCode.OK);
        (await install.KeyCallAsync("positions/POZ-2026-999/applications", key)).Status.ShouldBe(HttpStatusCode.NotFound);

        List<IntegrationCallRecord> records = await install.CallRecordsAsync();
        records.Select(r => (r.KeyId, r.At, r.List, r.PositionId, r.Items, r.TenantId))
            .ShouldBe([(id, first, IntegrationList.Positions, (Guid?)null, 1, install.AcmeId), (id, second, IntegrationList.Applications, open.Id, 1, install.AcmeId)]);

        JsonElement[] keys = [.. (await install.ListAsync(await install.TokenAsync())).Json.GetProperty("keys").EnumerateArray()];
        keys.Single(k => k.GetProperty("id").GetGuid() == id).GetProperty("lastUsedAt").GetDateTimeOffset().ShouldBe(second);
        keys.Single(k => k.GetProperty("id").GetGuid() == idle).GetProperty("lastUsedAt").ValueKind.ShouldBe(JsonValueKind.Null, "Never");
    }
}
