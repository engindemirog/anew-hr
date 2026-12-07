using System.Security.Cryptography;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Security;
using AnewHr.Infrastructure.Webhooks;
using AnewHr.UnitTests.CandidateCvs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>
/// Spec 0024, AC-4, AC-5: what the dispatcher does with one claimed delivery — checks the claim first, signs a fresh
/// timestamp, finishes with the schedule, and fails at once (sending nothing) when the secret does not open.
/// </summary>
public sealed class WebhookDispatcherTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Endpoint = Guid.CreateVersion7();

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));
    private readonly IWebhookDeliveryDirectory _directory = Substitute.For<IWebhookDeliveryDirectory>();
    private readonly IWebhookSender _sender = Substitute.For<IWebhookSender>();
    private readonly AesGcmWebhookSecretSealer _sealer = new(AesGcmCvSealerTests.Settings(RandomNumberGenerator.GetBytes(32)));
    private readonly WebhookSigningSecret _secret = WebhookSigningSecret.Generate();

    private readonly LineLogger _log = new();

    private WebhookDispatcher Dispatcher()
    {
        ServiceProvider services = new ServiceCollection().AddSingleton(_directory).BuildServiceProvider();
        return new WebhookDispatcher(services.GetRequiredService<IServiceScopeFactory>(), _sender, _sealer, _clock, _log);
    }

    /// <summary>The dispatcher's lines as written.</summary>
    private sealed class LineLogger : ILogger<WebhookDispatcher>
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue(formatter(state, exception));
    }

    private ClaimedDelivery Claimed(int attempts = 0, string? sealedSecret = null)
    {
        WebhookEvent queued = WebhookEvent.ApplicationCreated(Guid.CreateVersion7(), Tenant, _clock.GetUtcNow(), "POZ-2026-001", "A-0001", ApplicationStage.Screening);
        return new ClaimedDelivery(Guid.CreateVersion7(), Tenant, Endpoint, attempts, Guid.NewGuid(), queued, "https://hooks.example.test/in", sealedSecret ?? _sealer.Seal(_secret, Tenant, Endpoint));
    }

    private void Claim(params ClaimedDelivery[] claimed)
    {
        _directory.ClaimAsync(default, default, default, default!, default).ReturnsForAnyArgs(claimed, []);
        _directory.StillHeldAsync(default, default, default, default).ReturnsForAnyArgs(true);
        _directory.FinishAsync(default, default, default!, default!, default).ReturnsForAnyArgs(c => (c[2] as DeliveryFinish)?.Status);
    }

    private DeliveryFinish Finished() =>
        (DeliveryFinish)_directory.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IWebhookDeliveryDirectory.FinishAsync)).GetArguments()[2]!;

    [Fact]
    public async Task AC5_a_pass_claims_at_most_8_endpoints_10_deliveries_each_and_none_of_a_busy_one()
    {
        Claim();
        await Dispatcher().RunOnceAsync(Ct);
        await _directory.Received(1).ClaimAsync(_clock.GetUtcNow(), 8, 10, Arg.Is<IReadOnlyCollection<Guid>>(b => b.Count == 0), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AC4_a_delivered_attempt_is_signed_with_a_fresh_timestamp_over_the_exact_body()
    {
        ClaimedDelivery delivery = Claimed();
        Claim(delivery);
        _clock.Advance(TimeSpan.FromMinutes(3));
        WebhookRequest? sent = null;
        _sender.SendAsync(Arg.Do<WebhookRequest>(r => sent = r), Arg.Any<CancellationToken>()).Returns(new WebhookSendResult(WebhookOutcome.Delivered, 204, 12));

        await Dispatcher().RunOnceAsync(Ct);

        sent.ShouldNotBeNull();
        sent.EventId.ShouldBe(delivery.Event.Id);
        sent.Timestamp.ShouldBe(_clock.GetUtcNow().ToUnixTimeSeconds());
        sent.Body.ToArray().ShouldBe(WebhookBody.Compose(delivery.Event));
        sent.Signature.ShouldBe(WebhookSignature.Compute(_secret, sent.Timestamp, sent.Body.Span));
        Finished().ShouldBe(new DeliveryFinish(WebhookDeliveryStatus.Delivered, null, WebhookOutcome.Delivered, 204, _clock.GetUtcNow()));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 5)]
    [InlineData(2, 30)]
    [InlineData(3, 120)]
    [InlineData(4, 360)]
    public async Task AC5_a_failed_attempt_is_due_again_on_the_schedule(int attemptsBefore, int minutes)
    {
        Claim(Claimed(attemptsBefore));
        _sender.SendAsync(default!, Ct).ReturnsForAnyArgs(new WebhookSendResult(WebhookOutcome.TimedOut, null, 10_000));

        await Dispatcher().RunOnceAsync(Ct);

        Finished().ShouldBe(new DeliveryFinish(WebhookDeliveryStatus.Pending, _clock.GetUtcNow().AddMinutes(minutes), WebhookOutcome.TimedOut, null, _clock.GetUtcNow()));
    }

    [Fact]
    public async Task AC5_the_sixth_failed_attempt_fails_the_delivery()
    {
        Claim(Claimed(5));
        _sender.SendAsync(default!, Ct).ReturnsForAnyArgs(new WebhookSendResult(WebhookOutcome.HttpStatus, 500, 3));

        await Dispatcher().RunOnceAsync(Ct);

        Finished().ShouldBe(new DeliveryFinish(WebhookDeliveryStatus.Failed, null, WebhookOutcome.HttpStatus, 500, _clock.GetUtcNow()));
    }

    [Fact]
    public async Task AC5_a_secret_that_does_not_open_fails_the_delivery_at_once_and_sends_nothing()
    {
        string otherEndpoints = _sealer.Seal(_secret, Tenant, Guid.CreateVersion7());
        Claim(Claimed(sealedSecret: otherEndpoints));

        await Dispatcher().RunOnceAsync(Ct);

        await _sender.DidNotReceiveWithAnyArgs().SendAsync(default!, Ct);
        Finished().ShouldBe(new DeliveryFinish(WebhookDeliveryStatus.Failed, null, WebhookOutcome.SecretUnreadable, null, _clock.GetUtcNow()));
    }

    [Fact]
    public async Task AC8_a_claim_no_longer_held_sends_and_finishes_nothing()
    {
        Claim(Claimed());
        _directory.StillHeldAsync(default, default, default, Ct).ReturnsForAnyArgs(false);

        await Dispatcher().RunOnceAsync(Ct);

        await _sender.DidNotReceiveWithAnyArgs().SendAsync(default!, Ct);
        await _directory.DidNotReceiveWithAnyArgs().FinishAsync(default, default, default!, default!, Ct);
    }

    [Fact]
    public async Task AC5_an_attempt_record_names_ids_outcome_code_and_duration_only()
    {
        ClaimedDelivery delivery = Claimed();
        Claim(delivery);
        _sender.SendAsync(default!, Ct).ReturnsForAnyArgs(new WebhookSendResult(WebhookOutcome.HttpStatus, 418, 7));

        await Dispatcher().RunOnceAsync(Ct);

        var record = (WebhookAttemptRecord)_directory.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IWebhookDeliveryDirectory.FinishAsync)).GetArguments()[3]!;
        (record.TenantId, record.DeliveryId, record.EndpointId, record.Outcome, record.StatusCode, record.DurationMs, record.At)
            .ShouldBe((Tenant, delivery.Id, Endpoint, WebhookOutcome.HttpStatus, 418, 7, _clock.GetUtcNow()));
    }

    /// <summary>Review round 1, L-1: the claim is checked against the dispatcher's own clock right before sending.</summary>
    [Fact]
    public async Task L1_the_claim_is_checked_at_the_clock_s_time_right_before_sending()
    {
        Claim(Claimed());
        _clock.Advance(TimeSpan.FromSeconds(95));
        _sender.SendAsync(default!, Ct).ReturnsForAnyArgs(new WebhookSendResult(WebhookOutcome.Delivered, 204, 3));

        await Dispatcher().RunOnceAsync(Ct);

        await _directory.Received(1).StillHeldAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), _clock.GetUtcNow(), Arg.Any<CancellationToken>());
    }

    /// <summary>VERIFY round 1, F-5: the line names what the delivery is now, or that its claim was taken over — never "now .".</summary>
    [Theory]
    [InlineData(WebhookDeliveryStatus.Cancelled, "now Cancelled.")]
    [InlineData(null, "its claim was taken over")]
    public async Task F5_the_attempt_line_names_the_delivery_s_status_or_the_takeover(WebhookDeliveryStatus? after, string expected)
    {
        Claim(Claimed());
        _directory.FinishAsync(default, default, default!, default!, Ct).ReturnsForAnyArgs(after);
        _sender.SendAsync(default!, Ct).ReturnsForAnyArgs(new WebhookSendResult(WebhookOutcome.Delivered, 204, 3));

        await Dispatcher().RunOnceAsync(Ct);

        string line = _log.Lines.ShouldHaveSingleItem();
        line.ShouldContain(expected);
        line.ShouldNotContain("now .");
    }
}
