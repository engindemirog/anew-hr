using System.Collections.Concurrent;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnewHr.Infrastructure.Webhooks;

/// <summary>
/// Spec 0024, Clarify, Delivery (AC-4, AC-5, AC-6): works the delivery queue. A pass claims due deliveries for endpoints
/// that have no lane running (at most <see cref="MaxLanes"/> lanes, <see cref="PerEndpointPerPass"/> deliveries each) and
/// starts one lane per endpoint: its deliveries are sent one after another, so a slow endpoint delays only itself
/// (10 × 10 s stays inside the 2-minute lease). Per delivery: the claim is checked again (a disable or delete meanwhile
/// sends nothing), the secret unsealed, the body composed, signed with a fresh timestamp, sent, and the attempt finished
/// with the retry schedule. A body over 16 KB or a secret that does not open fails the delivery at once. Logged per
/// attempt: ids, outcome, status code and duration — never the address, the body, the signature or the secret.
/// </summary>
public sealed partial class WebhookDispatcher(
    IServiceScopeFactory scopes,
    IWebhookSender sender,
    IWebhookSecretSealer sealer,
    TimeProvider timeProvider,
    ILogger<WebhookDispatcher> logger)
{
    public const int MaxLanes = 8;
    public const int PerEndpointPerPass = 10;

    private readonly ConcurrentDictionary<Guid, Task> _lanes = new();
    private readonly SemaphoreSlim _passes = new(1, 1);

    /// <summary>The endpoints with a lane running.</summary>
    public IReadOnlyCollection<Guid> BusyEndpoints => [.. _lanes.Keys];

    /// <summary>A pass: claims and starts lanes without waiting for them; answers a task that ends when they have.</summary>
    public async Task<Task> StartPassAsync(CancellationToken cancellationToken)
    {
        await _passes.WaitAsync(cancellationToken);
        try
        {
            int free = MaxLanes - _lanes.Count;
            if (free <= 0)
            {
                return Task.CompletedTask;
            }

            IReadOnlyList<ClaimedDelivery> claimed;
            using (IServiceScope scope = scopes.CreateScope())
            {
                claimed = await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>()
                    .ClaimAsync(timeProvider.GetUtcNow(), free, PerEndpointPerPass, BusyEndpoints, cancellationToken);
            }

            List<Task> started = [];
            foreach (IGrouping<Guid, ClaimedDelivery> endpoint in claimed.GroupBy(c => c.EndpointId))
            {
                ClaimedDelivery[] deliveries = [.. endpoint];
                var lane = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                if (!_lanes.TryAdd(endpoint.Key, lane.Task))
                {
                    continue; // Not possible while passes are serialized; the leases expire and the deliveries come back.
                }

                started.Add(lane.Task);
                _ = Task.Run(
                    async () =>
                    {
                        try
                        {
                            await RunLaneAsync(deliveries, cancellationToken);
                        }
                        finally
                        {
                            _lanes.TryRemove(endpoint.Key, out _);
                            lane.SetResult();
                        }
                    },
                    CancellationToken.None);
            }

            return Task.WhenAll(started);
        }
        finally
        {
            _passes.Release();
        }
    }

    /// <summary>One pass and its lanes to the end (tests drive the worker this way).</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken) => await await StartPassAsync(cancellationToken);

    /// <summary>Every lane running now, to the end.</summary>
    public Task DrainAsync() => Task.WhenAll(_lanes.Values);

    private async Task RunLaneAsync(ClaimedDelivery[] deliveries, CancellationToken cancellationToken)
    {
        foreach (ClaimedDelivery delivery in deliveries)
        {
            try
            {
                await AttemptAsync(delivery, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return; // Shutting down: the lease expires and the delivery is claimed again.
            }
#pragma warning disable CA1031 // One delivery's failure never stops the lane; the lease brings it back.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                // The type only: a message may quote a value of the row.
                LogAttemptError(logger, delivery.Id, delivery.EndpointId, exception.GetType().Name);
            }
        }
    }

    private async Task AttemptAsync(ClaimedDelivery delivery, CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        IWebhookDeliveryDirectory directory = scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>();
        if (!await directory.StillHeldAsync(delivery.Id, delivery.LeaseToken, timeProvider.GetUtcNow(), cancellationToken))
        {
            return;
        }

        WebhookSendResult result;
        bool final = false;
        WebhookSigningSecret? secret = sealer.Unseal(delivery.SealedSecret, delivery.TenantId, delivery.EndpointId);
        byte[]? body = secret is null ? null : WebhookBody.Compose(delivery.Event);
        if (secret is null)
        {
            (result, final) = (new WebhookSendResult(WebhookOutcome.SecretUnreadable, null, 0), true);
        }
        else if (body is null)
        {
            (result, final) = (new WebhookSendResult(WebhookOutcome.BodyTooLarge, null, 0), true);
        }
        else if (!WebhookAddress.TryParse(delivery.Url, out WebhookAddress? address, out _))
        {
            result = new WebhookSendResult(WebhookOutcome.AddressNotAllowed, null, 0);
        }
        else
        {
            long timestamp = timeProvider.GetUtcNow().ToUnixTimeSeconds();
            result = await sender.SendAsync(
                new WebhookRequest(address, delivery.Event.Id, timestamp, WebhookSignature.Compute(secret, timestamp, body), body),
                cancellationToken);
        }

        DateTimeOffset at = timeProvider.GetUtcNow();
        int attempt = delivery.Attempts + 1;
        DeliveryFinish finish = result.Outcome == WebhookOutcome.Delivered
            ? new DeliveryFinish(WebhookDeliveryStatus.Delivered, null, result.Outcome, result.StatusCode, at)
            : (final ? null : WebhookRetrySchedule.DelayAfter(attempt)) is { } delay
                ? new DeliveryFinish(WebhookDeliveryStatus.Pending, at + delay, result.Outcome, result.StatusCode, at)
                : new DeliveryFinish(WebhookDeliveryStatus.Failed, null, result.Outcome, result.StatusCode, at);
        var record = new WebhookAttemptRecord(Guid.CreateVersion7(at), delivery.TenantId, delivery.Id, delivery.EndpointId, at, result.Outcome, result.StatusCode, result.DurationMs);
        if (await directory.FinishAsync(delivery.Id, delivery.LeaseToken, finish, record, CancellationToken.None) is { } now)
        {
            LogAttempt(logger, delivery.Id, attempt, delivery.EndpointId, result.Outcome, result.StatusCode, result.DurationMs, now);
        }
        else
        {
            LogAttemptTakenOver(logger, delivery.Id, delivery.EndpointId, result.Outcome, result.StatusCode, result.DurationMs);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Webhook delivery {DeliveryId} attempt {Attempt} to endpoint {EndpointId}: {Outcome} {StatusCode} in {DurationMs} ms, now {Status}.")]
    private static partial void LogAttempt(ILogger logger, Guid deliveryId, int attempt, Guid endpointId, WebhookOutcome outcome, int? statusCode, int durationMs, WebhookDeliveryStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Webhook delivery {DeliveryId} attempt to endpoint {EndpointId}: {Outcome} {StatusCode} in {DurationMs} ms; its claim was taken over, so the delivery was left as the newer claim made it.")]
    private static partial void LogAttemptTakenOver(ILogger logger, Guid deliveryId, Guid endpointId, WebhookOutcome outcome, int? statusCode, int durationMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Webhook delivery {DeliveryId} to endpoint {EndpointId} was not attempted to the end: {ExceptionType}.")]
    private static partial void LogAttemptError(ILogger logger, Guid deliveryId, Guid endpointId, string exceptionType);
}
