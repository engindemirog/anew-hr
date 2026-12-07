namespace AnewHr.Domain.Audit;

/// <summary>The changes to a webhook endpoint that are put on record (spec 0024, AC-7).</summary>
public enum WebhookEndpointChangeKind
{
    Registered,
    Disabled,
    Enabled,
    Deleted,
}
