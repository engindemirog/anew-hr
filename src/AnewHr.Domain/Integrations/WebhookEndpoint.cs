using AnewHr.Domain.Common;

namespace AnewHr.Domain.Integrations;

/// <summary>A webhook endpoint's status (spec 0024, Clarify, What an endpoint is; Disable, enable, delete).</summary>
public enum WebhookEndpointStatus
{
    Active,
    Disabled,
    Deleted,
}

/// <summary>
/// An HTTPS address of another system that an Administrator registered to receive the organization's application events
/// (spec 0024). It holds its address as typed (never shown with its query string, never logged), the events it
/// receives, its signing secret only sealed (destroyed on delete), its creator and its status with who changed it last.
/// Status changes are single conditional statements (the repository), so two people at once never both succeed.
/// </summary>
public sealed class WebhookEndpoint : ITenantOwned
{
    /// <summary>A name is 1–100 characters after trimming, counted as code points, as the database counts.</summary>
    public const int NameMaxLength = 100;

    /// <summary>At most 5 endpoints per organization that are not deleted (spec 0024, Clarify).</summary>
    public const int MaxNotDeleted = 5;

    public const int UrlMaxLength = 2048;

    private WebhookEndpoint()
    {
        Name = Url = string.Empty;
    }

    public WebhookEndpoint(Guid id, Guid tenantId, string name, string url, bool sendsApplicationCreated, bool sendsStageChanged, string sealedSecret, Guid createdByUserId, DateTimeOffset createdAt)
    {
        if (!sendsApplicationCreated && !sendsStageChanged)
        {
            throw new ArgumentException("An endpoint receives at least one event.", nameof(sendsApplicationCreated));
        }

        ArgumentException.ThrowIfNullOrEmpty(sealedSecret);
        Id = id;
        TenantId = tenantId;
        Name = name;
        Url = url;
        SendsApplicationCreated = sendsApplicationCreated;
        SendsStageChanged = sendsStageChanged;
        SealedSecret = sealedSecret;
        Status = WebhookEndpointStatus.Active;
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>As written, trimmed; unique among the organization's endpoints that are not deleted, case ignored.</summary>
    public string Name { get; private set; }

    /// <summary>The address as typed: shown without its query string, never written to a log line or a record.</summary>
    public string Url { get; private set; }

    public bool SendsApplicationCreated { get; private set; }

    public bool SendsStageChanged { get; private set; }

    /// <summary>The sealed signing secret; none exactly when the endpoint is deleted (the secret is destroyed).</summary>
    public string? SealedSecret { get; private set; }

    public WebhookEndpointStatus Status { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The last disable, enable or delete: when and by whom; none until the first.</summary>
    public DateTimeOffset? StatusChangedAt { get; private set; }

    public Guid? StatusChangedByUserId { get; private set; }

    public bool Sends(WebhookEventType type) => type == WebhookEventType.ApplicationCreated ? SendsApplicationCreated : SendsStageChanged;

    /// <summary>Neither the address nor the secret is printed.</summary>
    public override string ToString() => $"{nameof(WebhookEndpoint)} {{ Id = {Id}, Status = {Status} }}";
}
