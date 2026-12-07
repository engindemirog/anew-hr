namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// Keeps a webhook signing secret at rest (spec 0024, Clarify, Signing; AC-1, AC-9): AES-256-GCM under a subkey of the
/// installation's secret key, bound to the organization and the endpoint, so a stored value copied to another endpoint
/// or organization does not open. The sealed value is never printed either.
/// </summary>
public interface IWebhookSecretSealer
{
    string Seal(WebhookSigningSecret secret, Guid tenantId, Guid endpointId);

    /// <summary>The secret; none when the value was altered or belongs to another endpoint or organization.</summary>
    WebhookSigningSecret? Unseal(string sealedSecret, Guid tenantId, Guid endpointId);
}
