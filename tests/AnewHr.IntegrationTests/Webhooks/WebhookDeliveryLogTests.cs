using System.Net;
using System.Text.Json;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024, AC-7: an endpoint's delivery log lists its newest 100 deliveries, newest first, with event id, type, time,
/// status, attempts, last outcome and its time and — pending — the next attempt; never a payload field. The list's
/// <i>Last delivery</i> is the newest one's time and status, none before the first.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookDeliveryLogTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC7_the_log_shows_the_newest_100_of_105_newest_first_with_their_fields_and_no_payload()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, string secret) = await bed.Api.RegisteredAsync();
        string ada = await bed.Install.TokenAsync();
        Single(await bed.Api.ListAsync(ada), endpoint).GetProperty("lastDeliveryAt").ValueKind.ShouldBe(JsonValueKind.Null);
        ApiResult none = await bed.Api.DeliveriesAsync(ada, endpoint);
        (none.Json.GetProperty("deliveries").GetArrayLength(), none.Json.GetProperty("shown").GetInt32()).ShouldBe((0, 0), "shown counts the deliveries listed (VERIFY round 1, F-6)");

        var queued = new List<Guid>();
        for (int i = 0; i < 105; i++)
        {
            queued.AddRange(await bed.QueuedAsync(endpoint));
            bed.Install.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        bed.Receiver.Answer = _ => new ReceiverAnswer(503);
        ApiResult log = await bed.Api.DeliveriesAsync(ada, endpoint);
        log.Status.ShouldBe(HttpStatusCode.OK, log.Body);
        log.CacheControl.ShouldBe("no-store");
        JsonElement[] rows = [.. log.Json.GetProperty("deliveries").EnumerateArray()];
        rows.Length.ShouldBe(100);
        log.Json.GetProperty("shown").GetInt32().ShouldBe(100);
        rows.Select(r => r.GetProperty("id").GetGuid()).ShouldBe(Enumerable.Reverse(queued).Take(100));
        JsonElement first = rows[0];
        first.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["id", "eventId", "eventType", "occurredAt", "status", "attempts", "lastOutcome", "lastStatusCode", "lastAttemptAt", "nextAttemptAt"], ignoreOrder: true);
        (first.GetProperty("eventType").GetString(), first.GetProperty("status").GetString(), first.GetProperty("attempts").GetInt32()).ShouldBe(("ApplicationCreated", "Pending", 0));
        JsonElement summary = log.Json.GetProperty("endpoint");
        (summary.GetProperty("name").GetString(), summary.GetProperty("address").GetString(), summary.GetProperty("status").GetString())
            .ShouldBe(("Warehouse", "https://hooks.example.test/in?…", "Active"));
        foreach (string text in new[] { "POZ-2026-001", "A-0001", "position_business_id", "candidate_business_id", "QUERYSECRET", secret, "v1=" })
        {
            log.Body.ShouldNotContain(text);
        }

        // Worked: one pass sends 10 (the per-pass cap) — the last delivery shows the newest's status and time.
        await bed.RunOnceAsync();
        ApiResult after = await bed.Api.DeliveriesAsync(ada, endpoint);
        JsonElement oldestShown = after.Json.GetProperty("deliveries").EnumerateArray().Last();
        oldestShown.GetProperty("id").GetGuid().ShouldBe(queued[5]);
        oldestShown.GetProperty("status").GetString().ShouldBe("Pending");
        oldestShown.GetProperty("attempts").GetInt32().ShouldBe(1);
        oldestShown.GetProperty("lastOutcome").GetString().ShouldBe("HttpStatus");
        oldestShown.GetProperty("lastStatusCode").GetInt32().ShouldBe(503);
        oldestShown.GetProperty("lastAttemptAt").GetDateTimeOffset().ShouldBe(bed.Install.Clock.GetUtcNow());
        oldestShown.GetProperty("nextAttemptAt").GetDateTimeOffset().ShouldBe(bed.Install.Clock.GetUtcNow().AddMinutes(1));

        JsonElement listed = Single(await bed.Api.ListAsync(ada), endpoint);
        listed.GetProperty("lastDeliveryStatus").GetString().ShouldBe("Pending");
        listed.GetProperty("lastDeliveryAt").GetDateTimeOffset().ShouldBe(bed.Install.Clock.GetUtcNow().AddSeconds(-1), "the newest delivery, not yet tried: its time");
    }

    private static JsonElement Single(ApiResult list, Guid id) =>
        list.Json.GetProperty("endpoints").EnumerateArray().Single(e => e.GetProperty("id").GetGuid() == id);
}
