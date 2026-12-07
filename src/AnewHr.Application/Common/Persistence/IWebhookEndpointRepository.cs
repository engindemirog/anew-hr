using AnewHr.Domain.Integrations;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// One endpoint as the list shows it (spec 0024, User experience): the address as stored (the caller shows it without
/// its query string), never the secret. Names are staff names; the last delivery is the newest one's time and status.
/// </summary>
public sealed record WebhookEndpointRow(
    Guid Id,
    string Name,
    string Url,
    bool SendsApplicationCreated,
    bool SendsStageChanged,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    WebhookEndpointStatus Status,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    DateTimeOffset? LastDeliveryAt,
    WebhookDeliveryStatus? LastDeliveryStatus)
{
    public override string ToString() => $"{nameof(WebhookEndpointRow)} {{ Id = {Id}, Status = {Status} }}";
}

/// <summary>The fields a status change and the enabling check need: never the secret.</summary>
public sealed record WebhookEndpointState(Guid Id, string Name, string Url, WebhookEndpointStatus Status)
{
    public override string ToString() => $"{nameof(WebhookEndpointState)} {{ Id = {Id}, Status = {Status} }}";
}

/// <summary>Webhook endpoints of the current organization only (tenant filter, A7).</summary>
public interface IWebhookEndpointRepository
{
    Task<IReadOnlyList<WebhookEndpointRow>> ListAsync(CancellationToken cancellationToken);

    Task<WebhookEndpointState?> FindAsync(Guid endpointId, CancellationToken cancellationToken);

    /// <summary>Endpoints that are not deleted.</summary>
    Task<int> CountNotDeletedAsync(CancellationToken cancellationToken);

    /// <summary>Whether an endpoint that is not deleted has this name, case ignored (the database's <c>lower</c> on both sides).</summary>
    Task<bool> NameInUseAsync(string name, CancellationToken cancellationToken);

    void Add(WebhookEndpoint endpoint);

    /// <summary>
    /// Moves the endpoint from one of <paramref name="from"/> to <paramref name="to"/> with one conditional statement (the
    /// tenant filter applied), recording who and when; to <see cref="WebhookEndpointStatus.Deleted"/> it also destroys the
    /// sealed secret. Answers whether this call changed it; <see langword="null"/> when the organization has no such endpoint.
    /// </summary>
    Task<bool?> ChangeStatusAsync(Guid endpointId, WebhookEndpointStatus[] from, WebhookEndpointStatus to, Guid actorUserId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// Cancels every pending delivery of the endpoint; answers how many. A claimed one keeps its lease and token, so an
    /// attempt already on the wire is counted on it when it finishes (VERIFY round 1, F-5).
    /// </summary>
    Task<int> CancelPendingAsync(Guid endpointId, CancellationToken cancellationToken);
}
