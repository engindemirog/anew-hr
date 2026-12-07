using System.Net;
using System.Security.Cryptography;
using System.Text;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024, AC-4, AC-5 and AC-6 against the HTTPS stub receiver: what is sent (headers, exact body, signature), what an
/// answer does to the delivery, the retry schedule, the minute budget and one endpoint's slowness kept to itself.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookDeliveryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static string Signature(string secret, string timestamp, byte[] body)
    {
        byte[] signed = [.. Encoding.UTF8.GetBytes(timestamp + "."), .. body];
        return "v1=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed));
    }

    [Fact]
    public async Task AC4_an_added_application_is_posted_signed_with_business_ids_and_stage_codes_only()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, string secret) = await bed.Api.RegisteredAsync();
        (Position position, Candidate candidate) = await bed.PositionAndCandidateAsync();
        DateTimeOffset occurred = bed.Install.Clock.GetUtcNow();
        await bed.AddApplicationAsync(candidate, position);
        bed.Install.Clock.Advance(TimeSpan.FromSeconds(7));
        long sentAt = bed.Install.Clock.GetUtcNow().ToUnixTimeSeconds();

        await bed.RunOnceAsync();

        ReceivedWebhook received = bed.Receiver.Received.ShouldHaveSingleItem();
        WebhookEvent queued = (await TestTenants.QueryAsync(bed.Install.Factory, c => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.IgnoreQueryFilters(c.WebhookEvents), TestContext.Current.CancellationToken)));
        received.Host.ShouldBe("hooks.example.test");
        received.PathAndQuery.ShouldBe("/in?token=QUERYSECRET");
        received.Text.ShouldBe(
            $$$"""{"id":"{{{queued.Id:D}}}","type":"application.created","version":1,"occurred_at":"{{{occurred.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'}}}","data":{"position_business_id":"{{{position.BusinessId}}}","candidate_business_id":"{{{candidate.BusinessId}}}","stage":"Screening"}}""");
        received.Header("Content-Type").ShouldBe("application/json; charset=utf-8");
        received.Header("User-Agent").ShouldBe("AnewHr-Webhooks/1");
        received.Header("Anew-Webhook-Id").ShouldBe(queued.Id.ToString("D"));
        received.Header("Anew-Webhook-Timestamp").ShouldBe(sentAt.ToString(System.Globalization.CultureInfo.InvariantCulture));
        received.Header("Anew-Webhook-Signature").ShouldBe(Signature(secret, received.Header("Anew-Webhook-Timestamp")!, received.Body));
        received.Header("traceparent").ShouldBeNull();
        received.Header("Authorization").ShouldBeNull();
        received.Header("Cookie").ShouldBeNull();
        foreach (string seeded in new[] { "Ayşe", "Yılmaz", "ayse@example.test", "555", position.Title, candidate.Id.ToString(), position.Id.ToString(), secret })
        {
            received.Text.ShouldNotContain(seeded);
        }

        bed.Connector.Asked.ShouldHaveSingleItem().ShouldBe(new IPEndPoint(TestHostResolver.Public, 443), "connected to the checked address, never the name");
        WebhookDelivery delivery = (await bed.Api.DeliveryRowsAsync()).ShouldHaveSingleItem();
        (delivery.Status, delivery.Attempts, delivery.LastOutcome, delivery.LastStatusCode, delivery.LeaseToken).ShouldBe((WebhookDeliveryStatus.Delivered, 1, WebhookOutcome.Delivered, 204, null));
        WebhookAttemptRecord attempt = (await bed.Api.AttemptRecordsAsync()).ShouldHaveSingleItem();
        (attempt.DeliveryId, attempt.EndpointId, attempt.Outcome, attempt.StatusCode).ShouldBe((delivery.Id, endpoint, WebhookOutcome.Delivered, 204));
    }

    [Fact]
    public async Task AC4_a_stage_change_is_posted_with_from_and_to()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        await bed.Api.RegisteredAsync(events: ["ApplicationStageChanged"]);
        (Position position, Candidate candidate) = await bed.PositionAndCandidateAsync();
        await bed.AddApplicationAsync(candidate, position);
        Guid application = await TestTenants.QueryAsync(bed.Install.Factory, c => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.IgnoreQueryFilters(c.Applications).Select(a => a.Id), TestContext.Current.CancellationToken));
        string sena = await bed.Install.TokenAsync("sena@acme.test");
        uint version = (await bed.Install.Auth.SendAsync(HttpMethod.Get, $"{PipelineApi.Url}/{application}", accessToken: sena)).Json.GetProperty("version").GetUInt32();
        ApiResult moved = await bed.Install.Auth.SendAsync(
            HttpMethod.Post, $"{PipelineApi.Url}/{application}/moves", new { toStage = "Interview", reason = MoveReasons.For(ApplicationStage.Interview)[0].ToString(), rationale = PipelineApi.Rationale, version }, sena);
        moved.Status.ShouldBe(HttpStatusCode.OK, moved.Body);

        await bed.RunOnceAsync();

        string text = bed.Receiver.Received.ShouldHaveSingleItem().Text;
        text.ShouldContain("\"type\":\"application.stage_changed\"");
        text.ShouldEndWith($$$""""data":{"position_business_id":"{{{position.BusinessId}}}","candidate_business_id":"{{{candidate.BusinessId}}}","from":"Screening","to":"Interview"}}"""");
    }

    [Fact]
    public async Task AC5_a_failing_receiver_is_tried_again_on_the_schedule_with_the_same_id_and_body_then_failed_after_six()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, string secret) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint);
        bed.Receiver.Answer = _ => new ReceiverAnswer(503);
        TimeSpan[] schedule = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(6)];

        await bed.RunOnceAsync();
        foreach (TimeSpan wait in schedule)
        {
            WebhookDelivery pending = (await bed.Api.DeliveryRowsAsync()).Single();
            (pending.Status, pending.LastOutcome, pending.LastStatusCode).ShouldBe((WebhookDeliveryStatus.Pending, WebhookOutcome.HttpStatus, 503));
            pending.NextAttemptAt.ShouldBe(bed.Install.Clock.GetUtcNow() + wait);

            bed.Install.Clock.Advance(wait - TimeSpan.FromSeconds(1));
            int before = bed.Receiver.Received.Count;
            await bed.RunOnceAsync();
            bed.Receiver.Received.Count.ShouldBe(before, "not due yet");
            bed.Install.Clock.Advance(TimeSpan.FromSeconds(1));
            await bed.RunOnceAsync();
            bed.Receiver.Received.Count.ShouldBe(before + 1);
        }

        WebhookDelivery failed = (await bed.Api.DeliveryRowsAsync()).Single();
        (failed.Status, failed.Attempts, failed.LastOutcome).ShouldBe((WebhookDeliveryStatus.Failed, 6, WebhookOutcome.HttpStatus));
        ReceivedWebhook[] sent = [.. bed.Receiver.Received];
        sent.Length.ShouldBe(6);
        sent.Select(r => r.Header("Anew-Webhook-Id")).Distinct().ShouldHaveSingleItem();
        sent.Select(r => r.Text).Distinct().ShouldHaveSingleItem();
        sent.Select(r => r.Header("Anew-Webhook-Timestamp")).Distinct().Count().ShouldBe(6, "each attempt signs with its own time");
        sent.ShouldAllBe(r => r.Header("Anew-Webhook-Signature") == Signature(secret, r.Header("Anew-Webhook-Timestamp")!, r.Body));

        bed.Install.Clock.Advance(TimeSpan.FromDays(1));
        await bed.RunOnceAsync();
        bed.Receiver.Received.Count.ShouldBe(6, "a failed delivery is never sent again");
        (await bed.Api.AttemptRecordsAsync()).Count.ShouldBe(6);
    }

    [Theory]
    [InlineData(200, WebhookOutcome.Delivered, WebhookDeliveryStatus.Delivered)]
    [InlineData(299, WebhookOutcome.Delivered, WebhookDeliveryStatus.Delivered)]
    [InlineData(301, WebhookOutcome.RedirectNotFollowed, WebhookDeliveryStatus.Pending)]
    [InlineData(302, WebhookOutcome.RedirectNotFollowed, WebhookDeliveryStatus.Pending)]
    [InlineData(307, WebhookOutcome.RedirectNotFollowed, WebhookDeliveryStatus.Pending)]
    [InlineData(308, WebhookOutcome.RedirectNotFollowed, WebhookDeliveryStatus.Pending)]
    [InlineData(400, WebhookOutcome.HttpStatus, WebhookDeliveryStatus.Pending)]
    [InlineData(410, WebhookOutcome.HttpStatus, WebhookDeliveryStatus.Pending)]
    [InlineData(500, WebhookOutcome.HttpStatus, WebhookDeliveryStatus.Pending)]
    public async Task AC5_each_answer_status_ends_the_attempt_as_the_schedule_says_and_a_redirect_is_not_followed(int status, WebhookOutcome outcome, WebhookDeliveryStatus after)
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint);
        bed.Receiver.Answer = r => r.PathAndQuery.StartsWith("/in", StringComparison.Ordinal)
            ? new ReceiverAnswer(status, Location: status is >= 300 and < 400 ? "https://hooks.example.test/elsewhere" : null)
            : new ReceiverAnswer(204);

        await bed.RunOnceAsync();

        bed.Receiver.Received.ShouldHaveSingleItem().PathAndQuery.ShouldStartWith("/in", Case.Sensitive, "the redirect target is never requested");
        WebhookDelivery delivery = (await bed.Api.DeliveryRowsAsync()).Single();
        (delivery.Status, delivery.LastOutcome, delivery.LastStatusCode).ShouldBe((after, outcome, status));
    }

    [Fact]
    public async Task AC5_an_answer_body_is_never_read_and_a_receiver_too_slow_times_out_after_10_seconds()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint);
        bed.Receiver.Answer = _ => new ReceiverAnswer(200, BodyBytes: 8 * 1024 * 1024);

        await bed.RunOnceAsync();
        WebhookAttemptRecord big = (await bed.Api.AttemptRecordsAsync()).Single();
        big.Outcome.ShouldBe(WebhookOutcome.Delivered);
        big.DurationMs.ShouldBeLessThan(5_000, "an 8 MB answer body is not read");

        await bed.QueuedAsync(endpoint);
        bed.Receiver.Answer = _ => new ReceiverAnswer(204, Delay: TimeSpan.FromSeconds(30));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await bed.RunOnceAsync();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
        // Both attempts carry the same fake-clock instant, so their v7 ids do not order them: pick the other one.
        WebhookAttemptRecord slow = (await bed.Api.AttemptRecordsAsync()).Single(a => a.Id != big.Id);
        slow.Outcome.ShouldBe(WebhookOutcome.TimedOut);
        slow.StatusCode.ShouldBeNull();
        slow.DurationMs.ShouldBeInRange(9_500, 15_000);
    }

    /// <summary>
    /// VERIFY round 1, F-3: an answer whose body takes about 25 s to stream (past the 10 s attempt) ends the attempt as
    /// soon as its headers are in, and the connection closes long before the body could have been read.
    /// </summary>
    [Fact]
    public async Task F3_an_answer_body_that_outlasts_the_attempt_is_never_read()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint);
        const int body = 4 * 1024 * 1024;
        bed.Receiver.Answer = _ => new ReceiverAnswer(200, BodyBytes: body, BodyPace: TimeSpan.FromMilliseconds(100));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await bed.RunOnceAsync();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5), "the attempt does not wait for the body");
        WebhookAttemptRecord attempt = (await bed.Api.AttemptRecordsAsync()).Single();
        (attempt.Outcome, attempt.StatusCode).ShouldBe((WebhookOutcome.Delivered, (int?)200));
        attempt.DurationMs.ShouldBeLessThan(3_000);

        // The receiver's writes fail once the sender has closed the connection: far less than the body went out.
        await bed.Receiver.PacedBodyEnded.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15), "the stream was cut off, not written to the end (about 25 s)");
        bed.Receiver.BodiesWritten.ShouldBe(0);
        bed.Receiver.BodyBytesSent.ShouldBeLessThan(body / 4);
    }

    [Fact]
    public async Task AC5_a_receiver_that_refuses_the_connection_or_presents_an_untrusted_certificate_fails_the_attempt()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        IPAddress unmapped = IPAddress.Parse("93.184.215.15");
        bed.Api.Resolver.Set(TestHostResolver.Hooks, unmapped);
        await bed.QueuedAsync(endpoint);

        await bed.RunOnceAsync();

        (await bed.Api.AttemptRecordsAsync()).Single().Outcome.ShouldBe(WebhookOutcome.ConnectionFailed);
        bed.Receiver.Received.ShouldBeEmpty();

        // A name the certificate does not cover: refused by name validation, never sent.
        bed.Api.Resolver.Set("receiver.other.test", TestHostResolver.Public);
        (Guid other, _) = await bed.Api.RegisteredAsync("Other", "https://receiver.other.test/in");
        await bed.QueuedAsync(other);
        await bed.RunOnceAsync();
        (await bed.Api.AttemptRecordsAsync()).Single(a => a.EndpointId == other).Outcome.ShouldBe(WebhookOutcome.TlsFailed);
        bed.Receiver.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC6_an_endpoint_receives_at_most_60_attempts_a_minute_and_the_rest_wait()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint, 100);

        for (int pass = 0; pass < 10; pass++)
        {
            await bed.RunOnceAsync();
        }

        bed.Receiver.Received.Count.ShouldBe(60);
        (await bed.Api.DeliveryRowsAsync()).Count(d => d.Status == WebhookDeliveryStatus.Pending && d.Attempts == 0).ShouldBe(40, "waiting, never failed for it");

        bed.Install.Clock.Advance(TimeSpan.FromSeconds(61));
        for (int pass = 0; pass < 5; pass++)
        {
            await bed.RunOnceAsync();
        }

        bed.Receiver.Received.Count.ShouldBe(100);
        (await bed.Api.DeliveryRowsAsync()).ShouldAllBe(d => d.Status == WebhookDeliveryStatus.Delivered && d.Attempts == 1);
        bed.Receiver.Received.Select(r => r.Header("Anew-Webhook-Id")).Distinct().Count().ShouldBe(100);
    }

    [Fact]
    public async Task AC6_a_slow_endpoint_delays_only_itself()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        bed.Api.Resolver.Set("slow.example.test", TestHostResolver.Public);
        (Guid slow, _) = await bed.Api.RegisteredAsync("Slow", "https://slow.example.test/in");
        (Guid fast, _) = await bed.Api.RegisteredAsync("Fast");
        await bed.QueuedAsync(slow, 3);
        await bed.QueuedAsync(fast, 5);
        bed.Receiver.Answer = r => new ReceiverAnswer(204, Delay: r.Host == "slow.example.test" ? TimeSpan.FromSeconds(3) : TimeSpan.Zero);

        Task lanes = await bed.Dispatcher.StartPassAsync(TestContext.Current.CancellationToken);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (bed.Receiver.Received.Count(r => r.Host == "hooks.example.test") < 5 && watch.Elapsed < TimeSpan.FromSeconds(8))
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3), "the fast endpoint's five went while the slow one's first waited");
        bed.Dispatcher.BusyEndpoints.ShouldContain(slow);

        // The receiver records a request before its lane finishes: wait until the fast lane is done, the slow one still busy.
        while (bed.Dispatcher.BusyEndpoints.Contains(fast) && watch.Elapsed < TimeSpan.FromSeconds(8))
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        bed.Dispatcher.BusyEndpoints.ShouldBe([slow], "the fast lane finished; the slow one still waits");

        // A pass meanwhile claims nothing more for the busy endpoint.
        await bed.QueuedAsync(fast, 1);
        await bed.RunOnceAsync();
        bed.Receiver.Received.Count(r => r.Host == "hooks.example.test").ShouldBe(6);
        await lanes;
        bed.Receiver.Received.Count(r => r.Host == "slow.example.test").ShouldBe(3);
        (await bed.Api.DeliveryRowsAsync()).ShouldAllBe(d => d.Status == WebhookDeliveryStatus.Delivered);
    }

    [Fact]
    public async Task AC8_an_endpoint_disabled_while_its_deliveries_are_claimed_receives_nothing_more()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint, 3);
        var first = new TaskCompletionSource();
        bed.Receiver.Answer = _ =>
        {
            first.TrySetResult();
            return new ReceiverAnswer(204, Delay: TimeSpan.FromSeconds(2));
        };

        Task lanes = await bed.Dispatcher.StartPassAsync(TestContext.Current.CancellationToken);
        await first.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        (await bed.Api.DisableAsync(await bed.Install.TokenAsync(), endpoint)).Status.ShouldBe(HttpStatusCode.OK);
        await lanes;

        bed.Receiver.Received.Count.ShouldBe(1, "the one already on the wire, none after");
        List<WebhookDelivery> rows = await bed.Api.DeliveryRowsAsync();
        rows.ShouldAllBe(d => d.Status == WebhookDeliveryStatus.Cancelled, "the attempt finishing after the disable does not overwrite it");
        (await bed.Api.AttemptRecordsAsync()).ShouldHaveSingleItem().Outcome.ShouldBe(WebhookOutcome.Delivered);
    }

    /// <summary>
    /// VERIFY round 1, F-5: the endpoint is deleted while an attempt is on the wire. The delivery stays <i>Cancelled</i>,
    /// and that attempt is counted on it — attempts, outcome, status code and time agree with its attempt record — and the
    /// attempt's log line names the status.
    /// </summary>
    [Fact]
    public async Task F5_an_attempt_in_flight_when_its_endpoint_is_deleted_is_counted_on_the_cancelled_delivery()
    {
        var logs = new CapturingLoggerProvider();
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation(), logs);
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint, 2);
        var first = new TaskCompletionSource();
        bed.Receiver.Answer = _ =>
        {
            first.TrySetResult();
            return new ReceiverAnswer(204, Delay: TimeSpan.FromSeconds(2));
        };

        Task lanes = await bed.Dispatcher.StartPassAsync(TestContext.Current.CancellationToken);
        await first.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        (await bed.Api.DeleteAsync(await bed.Install.TokenAsync(), endpoint)).Status.ShouldBe(HttpStatusCode.OK);
        await lanes;

        bed.Receiver.Received.Count.ShouldBe(1, "the one already on the wire, none after");
        WebhookAttemptRecord record = (await bed.Api.AttemptRecordsAsync()).ShouldHaveSingleItem();
        List<WebhookDelivery> rows = await bed.Api.DeliveryRowsAsync();
        rows.ShouldAllBe(d => d.Status == WebhookDeliveryStatus.Cancelled);
        WebhookDelivery attempted = rows.Single(d => d.Id == record.DeliveryId);
        (attempted.Attempts, attempted.LastOutcome, attempted.LastStatusCode, attempted.LastAttemptAt).ShouldBe((1, (WebhookOutcome?)record.Outcome, record.StatusCode, (DateTimeOffset?)record.At));
        WebhookDelivery untouched = rows.Single(d => d.Id != record.DeliveryId);
        (untouched.Attempts, untouched.LastOutcome).ShouldBe((0, (WebhookOutcome?)null));

        string[] lines = [.. logs.Lines.Where(l => l.Contains("Webhook delivery", StringComparison.Ordinal))];
        lines.ShouldContain(l => l.Contains($"Webhook delivery {record.DeliveryId} attempt 1", StringComparison.Ordinal) && l.Contains("now Cancelled.", StringComparison.Ordinal));
        lines.ShouldNotContain(l => l.Contains("now .", StringComparison.Ordinal));
    }
}
