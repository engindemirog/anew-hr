using System.Text.RegularExpressions;
using AnewHr.Domain.Common;
using AnewHr.Domain.Engine;

namespace AnewHr.Domain.Audit;

/// <summary>
/// What an engine entry of the audit log records beside the entry (spec 0013, Clarify, Audit; AC-8): the provider and
/// the model, and for an engine call its purpose, the engine version, the outcome, the number of attempts and the
/// duration. Append-only like the entry (the database refuses UPDATE, DELETE and TRUNCATE). It holds <b>no prompt, no
/// answer, no key, not even its last four, and no personal data</b>: its only texts are the model id and the engine
/// version, each checked to be one (here and by the database).
/// </summary>
public sealed partial class AuditEngineDetail : ITenantOwned
{
    public const int EngineVersionMaxLength = 128;

    private AuditEngineDetail()
    {
    }

    private AuditEngineDetail(AuditLogEntry entry, EngineProvider? provider, string? model, EnginePurpose? purpose, string? engineVersion, EngineOutcome? outcome, short? attempts, int? durationMs)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.Action.IsEngineAction())
        {
            throw new ArgumentException("Only an engine entry has engine details.", nameof(entry));
        }

        if ((provider is null) != (model is null))
        {
            throw new ArgumentException("A provider and a model come together, or neither does.", nameof(model));
        }

        if (model is not null && !ModelPattern().IsMatch(model))
        {
            throw new ArgumentException("A model id is lower-case letters, digits, dots and dashes.", nameof(model));
        }

        if (engineVersion is not null && !EngineVersionPattern().IsMatch(engineVersion))
        {
            throw new ArgumentException("An engine version is the product and instruction versions only.", nameof(engineVersion));
        }

        AuditEntryId = entry.Id;
        TenantId = entry.TenantId;
        Provider = provider;
        Model = model;
        Purpose = purpose;
        EngineVersion = engineVersion;
        Outcome = outcome;
        Attempts = attempts;
        DurationMs = durationMs;
    }

    /// <summary>
    /// An engine call: a connection test or a gateway call (Clarify, Audit). Only a call of an organization with no
    /// set-up has neither provider nor model (outcome <see cref="EngineOutcome.NotConfigured"/>).
    /// </summary>
    public static AuditEngineDetail ForCall(AuditLogEntry entry, EngineProvider? provider, string? model, EnginePurpose purpose, string engineVersion, EngineOutcome outcome, int attempts, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Action != AuditAction.EngineCalled)
        {
            throw new ArgumentException("Call figures belong to an engine call.", nameof(entry));
        }

        if ((provider is null) != (outcome == EngineOutcome.NotConfigured))
        {
            throw new ArgumentException("Only a call with no set-up has no provider.", nameof(provider));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(attempts);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(attempts, short.MaxValue);
        return new AuditEngineDetail(entry, provider, model, purpose, engineVersion, outcome, (short)attempts, (int)Math.Clamp(Math.Round(duration.TotalMilliseconds), 0, int.MaxValue));
    }

    /// <summary>A set-up change: saved, model changed, key replaced or removed — the provider and the model only.</summary>
    public static AuditEngineDetail ForSetupChange(AuditLogEntry entry, EngineProvider provider, string model)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Action == AuditAction.EngineCalled)
        {
            throw new ArgumentException("A set-up change is not an engine call.", nameof(entry));
        }

        return new AuditEngineDetail(entry, provider, model, null, null, null, null, null);
    }

    /// <summary>The shape of a model id (the database checks the same); the catalogue says which are offered.</summary>
    public const string ModelShape = "^[a-z0-9][a-z0-9.-]{0,63}$";

    /// <summary>The shape of an engine version: the product version, a slash, the task's instruction version.</summary>
    public const string EngineVersionShape = "^[0-9A-Za-z.+_-]{1,96}/[0-9A-Za-z.-]{1,31}$";

    public Guid AuditEntryId { get; }

    public Guid TenantId { get; }

    /// <summary>Empty only for a call of an organization with no set-up.</summary>
    public EngineProvider? Provider { get; }

    public string? Model { get; }

    public EnginePurpose? Purpose { get; }

    public string? EngineVersion { get; }

    public EngineOutcome? Outcome { get; }

    public short? Attempts { get; }

    public int? DurationMs { get; }

    [GeneratedRegex(ModelShape, RegexOptions.CultureInvariant)]
    private static partial Regex ModelPattern();

    [GeneratedRegex(EngineVersionShape, RegexOptions.CultureInvariant)]
    private static partial Regex EngineVersionPattern();
}
