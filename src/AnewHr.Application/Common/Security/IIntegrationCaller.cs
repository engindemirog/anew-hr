namespace AnewHr.Application.Common.Security;

/// <summary>
/// The verified integration key of the current request (spec 0023), if any: set once by
/// <c>IntegrationRequestAuthorizationBehavior</c> after the key, its limit and its permission passed, and read by the
/// integration handlers and the tenant filter. Nothing else sets it, and it holds no key text.
/// </summary>
public interface IIntegrationCaller
{
    Guid? KeyId { get; }

    Guid? TenantId { get; }
}

/// <summary>The scoped holder behind <see cref="IIntegrationCaller"/>; only the integration behaviour calls <see cref="Verified"/>.</summary>
public sealed class IntegrationCaller : IIntegrationCaller
{
    public Guid? KeyId { get; private set; }

    public Guid? TenantId { get; private set; }

    /// <summary>Records the verified key once per request; a second call is a programming error.</summary>
    public void Verified(Guid keyId, Guid tenantId)
    {
        if (KeyId is not null)
        {
            throw new InvalidOperationException("The integration caller is set once per request.");
        }

        KeyId = keyId;
        TenantId = tenantId;
    }

    public override string ToString() => $"{nameof(IntegrationCaller)} {{ KeyId = {KeyId} }}";
}
