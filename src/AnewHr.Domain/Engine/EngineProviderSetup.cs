using AnewHr.Domain.Common;

namespace AnewHr.Domain.Engine;

/// <summary>
/// An organization's engine provider set-up (spec 0013, Requirement 1; S7): at most one per organization, keyed by
/// it. It holds the key only <b>encrypted</b> (<see cref="ProtectedKey"/>, bound to the organization) and its last
/// four characters for the screen; the key itself never reaches this type. A new key or model resets the last
/// connection test to "not tested". Removing the set-up deletes the row (and with it the stored key) for good.
/// </summary>
public sealed class EngineProviderSetup : ITenantOwned
{
    private EngineProviderSetup()
    {
    }

    private EngineProviderSetup(Guid tenantId, EngineProvider provider, string model, string protectedKey, string keyLastFour, DateTimeOffset at, Guid actorUserId)
    {
        TenantId = tenantId;
        Provider = provider;
        Model = RequireOffered(provider, model);
        SetKey(protectedKey, keyLastFour);
        Touch(at, actorUserId);
    }

    public static EngineProviderSetup Create(Guid tenantId, EngineProvider provider, string model, string protectedKey, string keyLastFour, DateTimeOffset at, Guid actorUserId) =>
        new(tenantId, provider, model, protectedKey, keyLastFour, at, actorUserId);

    public Guid TenantId { get; private set; }

    public EngineProvider Provider { get; private set; }

    public string Model { get; private set; } = string.Empty;

    /// <summary>The key encrypted under the installation's secret key, bound to <see cref="TenantId"/>; never the key.</summary>
    public string ProtectedKey { get; private set; } = string.Empty;

    public string KeyLastFour { get; private set; } = string.Empty;

    public ConnectionTestOutcome? LastTestOutcome { get; private set; }

    public DateTimeOffset? LastTestedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid UpdatedByUserId { get; private set; }

    /// <summary>Another model of the same provider; the key stays, the last test is reset (Requirement 2, AC-1).</summary>
    public void ChangeModel(string model, DateTimeOffset at, Guid actorUserId)
    {
        Model = RequireOffered(Provider, model);
        ResetTest();
        Touch(at, actorUserId);
    }

    /// <summary>The new key overwrites the old one; the last test is reset (Requirement 2, AC-1).</summary>
    public void ReplaceKey(string protectedKey, string keyLastFour, DateTimeOffset at, Guid actorUserId)
    {
        SetKey(protectedKey, keyLastFour);
        ResetTest();
        Touch(at, actorUserId);
    }

    /// <summary>Kept, not touched: a test changes neither who last changed the set-up nor when (AC-4).</summary>
    public void RecordTest(ConnectionTestOutcome outcome, DateTimeOffset at)
    {
        LastTestOutcome = outcome;
        LastTestedAt = ToStoredPrecision(at);
    }

    /// <summary>
    /// <paramref name="at"/> in UTC, cut to microseconds, the precision PostgreSQL stores: a time kept and answered is the
    /// value a later read gives back (spec 0013, VERIFY Info-4 and round 2 Info-2).
    /// </summary>
    public static DateTimeOffset ToStoredPrecision(DateTimeOffset at)
    {
        DateTimeOffset utc = at.ToUniversalTime();
        return utc.AddTicks(-(utc.UtcTicks % TimeSpan.TicksPerMicrosecond));
    }

    /// <summary>No key material, not even its last four: this text may reach a log line (S7).</summary>
    public override string ToString() => $"{nameof(EngineProviderSetup)} {{ TenantId = {TenantId}, Provider = {Provider}, Model = {Model} }}";

    private static string RequireOffered(EngineProvider provider, string model) =>
        EngineModelCatalogue.Offers(provider, model) ? model : throw new ArgumentException("The model is not offered for the provider; the validator refuses it first.", nameof(model));

    private void SetKey(string protectedKey, string keyLastFour)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectedKey);
        ArgumentException.ThrowIfNullOrEmpty(keyLastFour);
        if (keyLastFour.EnumerateRunes().Count() > ProviderKeyRules.ShownLength)
        {
            throw new ArgumentException("Only the last four characters of a key are kept readable.", nameof(keyLastFour));
        }

        ProtectedKey = protectedKey;
        KeyLastFour = keyLastFour;
    }

    private void ResetTest()
    {
        LastTestOutcome = null;
        LastTestedAt = null;
    }

    private void Touch(DateTimeOffset at, Guid actorUserId)
    {
        UpdatedAt = ToStoredPrecision(at);
        UpdatedByUserId = actorUserId;
    }
}
