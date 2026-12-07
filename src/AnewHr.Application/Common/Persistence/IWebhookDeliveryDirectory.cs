using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// A claimed delivery with what sending it needs: the event, the endpoint's address and sealed secret, the attempts made
/// and the claim's token. Its text form names ids only.
/// </summary>
public sealed record ClaimedDelivery(Guid Id, Guid TenantId, Guid EndpointId, int Attempts, Guid LeaseToken, WebhookEvent Event, string Url, string SealedSecret)
{
    public override string ToString() => $"{nameof(ClaimedDelivery)} {{ Id = {Id}, EndpointId = {EndpointId} }}";
}

/// <summary>How an attempt changes its delivery: delivered, due again at a time, or failed for good.</summary>
public sealed record DeliveryFinish(WebhookDeliveryStatus Status, DateTimeOffset? NextAttemptAt, WebhookOutcome Outcome, int? StatusCode, DateTimeOffset At);

/// <summary>
/// The worker's port to the delivery queue across organizations (spec 0024, Clarify, Delivery; AC-5, AC-6; S4 — the
/// listed bypass of the tenant filter, A7: the worker serves every organization, each delivery carries its tenant, and
/// its endpoint and event are joined on it).
/// </summary>
public interface IWebhookDeliveryDirectory
{
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>At most this many attempts reach one endpoint within any 60 s (spec 0024, Clarify, Volume bounds).</summary>
    public const int PerEndpointPerMinute = 60;

    /// <summary>
    /// Claims due deliveries in one short transaction (serialized among claimers, so the minute budget holds across
    /// processes): <i>Pending</i>, due at <paramref name="now"/>, not held by an unexpired lease, of an <i>Active</i>
    /// endpoint not in <paramref name="busyEndpoints"/>; at most <paramref name="endpoints"/> endpoints and
    /// <paramref name="perEndpoint"/> deliveries each, oldest due first, and never more for an endpoint than its minute
    /// budget leaves (attempts of the last 60 s and deliveries held right now count). Each is held until
    /// <paramref name="now"/> + <see cref="Lease"/> under a new token.
    /// </summary>
    Task<IReadOnlyList<ClaimedDelivery>> ClaimAsync(DateTimeOffset now, int endpoints, int perEndpoint, IReadOnlyCollection<Guid> busyEndpoints, CancellationToken cancellationToken);

    /// <summary>Whether the claim still holds (not cancelled, not taken over): checked right before sending.</summary>
    Task<bool> StillHeldAsync(Guid deliveryId, Guid leaseToken, CancellationToken cancellationToken);

    /// <summary>
    /// In one short transaction: appends <paramref name="record"/>, and updates the delivery as <paramref name="finish"/>
    /// says only while <paramref name="leaseToken"/> still holds (a claim taken over or cancelled meanwhile is not
    /// overwritten). Answers whether the delivery was updated.
    /// </summary>
    Task<bool> FinishAsync(Guid deliveryId, Guid leaseToken, DeliveryFinish finish, WebhookAttemptRecord record, CancellationToken cancellationToken);
}
