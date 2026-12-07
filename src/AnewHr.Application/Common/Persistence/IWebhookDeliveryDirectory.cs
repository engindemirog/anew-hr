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
    /// One organization holds at most this many lanes at any time, with no exception (not even when it is the only one
    /// with deliveries ready): its endpoints busy in the claiming process or with an unexpired held delivery in any
    /// process count (review round 1, M-1; plan A-20, VERIFY round 2 F-8).
    /// </summary>
    public const int LanesPerOrganization = 2;

    /// <summary>
    /// Claims due deliveries in one short transaction (serialized among claimers, so the minute budget and the lane rules
    /// hold across processes): <i>Pending</i>, due at <paramref name="now"/>, of an <i>Active</i> endpoint that is not in
    /// <paramref name="busyEndpoints"/> and has no delivery held by an unexpired lease in any process (one lane per
    /// endpoint cluster-wide); at most <see cref="LanesPerOrganization"/> lanes per organization in all, endpoints in
    /// turns (least recently served first), at most <paramref name="endpoints"/> endpoints and
    /// <paramref name="perEndpoint"/> deliveries each (1 after a timed-out attempt), oldest due first, and never more for
    /// an endpoint than its minute budget leaves (attempts of the last 60 s). Each is held until
    /// <paramref name="now"/> + <see cref="Lease"/> under a new token.
    /// </summary>
    Task<IReadOnlyList<ClaimedDelivery>> ClaimAsync(DateTimeOffset now, int endpoints, int perEndpoint, IReadOnlyCollection<Guid> busyEndpoints, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the claim still holds (not cancelled, not taken over) and its lease outlasts one more attempt — later than
    /// <paramref name="now"/> + <see cref="Integrations.IWebhookSender.AttemptTimeout"/>: checked right before sending
    /// (review round 1, L-1; a lane that ran past its lease skips the delivery, and the next claim takes it).
    /// </summary>
    Task<bool> StillHeldAsync(Guid deliveryId, Guid leaseToken, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// In one short transaction: appends <paramref name="record"/>, and updates the delivery as <paramref name="finish"/>
    /// says only while <paramref name="leaseToken"/> still holds (a claim taken over meanwhile is not overwritten). A
    /// delivery cancelled while this attempt was in flight keeps <i>Cancelled</i>, and the attempt is counted on it
    /// (attempts, last outcome, status code and time), so it agrees with its attempt records (VERIFY round 1, F-5).
    /// Answers the delivery's status after the finish, or <see langword="null"/> when the claim was taken over.
    /// </summary>
    Task<WebhookDeliveryStatus?> FinishAsync(Guid deliveryId, Guid leaseToken, DeliveryFinish finish, WebhookAttemptRecord record, CancellationToken cancellationToken);
}
