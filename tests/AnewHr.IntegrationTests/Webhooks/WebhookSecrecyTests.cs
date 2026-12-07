using System.Net;
using System.Text.Json;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024, AC-9: with every log category at Trace, across registering, a delivered, a failed, a redirected and a
/// refused-address attempt, disabling, enabling and deleting, no log line, problem answer or record holds the signing
/// secret, its sealed value, the address's query string or the payload's business ids.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookSecrecyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC9_no_log_line_answer_or_record_holds_the_secret_its_sealed_value_the_query_string_or_a_business_id()
    {
        var logs = new CapturingLoggerProvider();
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation(), logs);
        string ada = await bed.Install.TokenAsync();
        var answers = new List<ApiResult>();

        // Registering (and a refused registration of a private address carrying its own query string).
        ApiResult registered = await bed.Api.RegisterAsync(ada);
        registered.Status.ShouldBe(HttpStatusCode.OK, registered.Body);
        Guid endpoint = registered.Json.GetProperty("id").GetGuid();
        string secret = registered.Json.GetProperty("secret").GetString()!;
        answers.Add(await bed.Api.RegisterAsync(ada, "Inside", "https://10.0.0.5/in?token=PRIVATESECRET", code: "000000"));
        string sealedSecret = (await bed.Api.EndpointsAsync()).Single().SealedSecret!;

        // A delivered attempt of a real action (business ids in the body), then failed, redirected and refused ones.
        (Position position, Candidate candidate) = await bed.PositionAndCandidateAsync();
        await bed.AddApplicationAsync(candidate, position);
        await bed.RunOnceAsync();
        bed.Receiver.Answer = _ => new ReceiverAnswer(500);
        await bed.QueuedAsync(endpoint);
        await bed.RunOnceAsync();
        bed.Receiver.Answer = _ => new ReceiverAnswer(302, Location: "https://hooks.example.test/next?token=REDIRECTSECRET");
        bed.Install.Clock.Advance(TimeSpan.FromMinutes(1));
        await bed.RunOnceAsync();
        bed.Api.Resolver.Set(TestHostResolver.Hooks, IPAddress.Parse("169.254.169.254"));
        bed.Install.Clock.Advance(TimeSpan.FromMinutes(5));
        await bed.RunOnceAsync();
        bed.Api.Resolver.Set(TestHostResolver.Hooks, TestHostResolver.Public);
        (await bed.Api.AttemptRecordsAsync()).Select(a => a.Outcome).ShouldBe(
            [WebhookOutcome.Delivered, WebhookOutcome.HttpStatus, WebhookOutcome.RedirectNotFollowed, WebhookOutcome.AddressNotAllowed], ignoreOrder: true);

        // Disabling, enabling, deleting; the list and the delivery log along the way.
        answers.Add(await bed.Api.ListAsync(ada));
        answers.Add(await bed.Api.DeliveriesAsync(ada, endpoint));
        answers.Add(await bed.Api.DisableAsync(ada, endpoint));
        answers.Add(await bed.Api.EnableAsync(ada, endpoint, "000000"));
        answers.Add(await bed.Api.EnableAsync(await bed.Install.TokenAsync(), endpoint));
        answers.Add(await bed.Api.DeleteAsync(await bed.Install.TokenAsync(), endpoint));
        answers.Add(await bed.Api.DeleteAsync(await bed.Install.TokenAsync(), endpoint));
        answers.Add(await bed.Api.ListAsync(await bed.Install.TokenAsync()));
        answers.Add(await bed.Api.DeliveriesAsync(await bed.Install.TokenAsync(), endpoint));
        answers.Select(a => a.Status).ShouldBe(
            [HttpStatusCode.BadRequest, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Unauthorized, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.OK, HttpStatusCode.OK]);

        string[] forbidden =
        [
            secret, secret["anhr_whsec_".Length..], sealedSecret, sealedSecret["w1.".Length..],
            "QUERYSECRET", "PRIVATESECRET", "REDIRECTSECRET", position.BusinessId, candidate.BusinessId, "A-0001", "POZ-2026-001",
        ];
        string[] lines = [.. logs.Lines];
        lines.ShouldContain(l => l.Contains("Executing action method", StringComparison.Ordinal), "MVC logged its actions at Trace");
        lines.ShouldContain(l => l.Contains("Webhook delivery", StringComparison.Ordinal), "the attempts were logged");
        string[] stored = await TestTenants.QueryAsync(bed.Install.Factory, async c =>
            (await c.WebhookEndpointChangeRecords.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct)).Select(r => JsonSerializer.Serialize(r))
            .Concat((await c.WebhookAttemptRecords.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct)).Select(r => JsonSerializer.Serialize(r)))
            .Concat((await c.WebhookDeliveries.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct)).Select(r => JsonSerializer.Serialize(r)))
            .ToArray());
        foreach (string text in forbidden)
        {
            lines.ShouldNotContain(l => l.Contains(text, StringComparison.Ordinal), $"a log line holds {text}");
            answers.ShouldNotContain(a => a.Body.Contains(text, StringComparison.Ordinal), $"an answer holds {text}");
            stored.ShouldNotContain(r => r.Contains(text, StringComparison.Ordinal), $"a record holds {text}");
        }

        lines.ShouldNotContain(l => l.Contains("hooks.example.test/in", StringComparison.Ordinal) && l.Contains('?', StringComparison.Ordinal), "no logged address with its query");
    }
}
