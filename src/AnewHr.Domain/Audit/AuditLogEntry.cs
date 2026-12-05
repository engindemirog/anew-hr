using System.Text.RegularExpressions;
using AnewHr.Domain.Common;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One entry of the organization's audit log (spec 0011, BR-08, S6): who did what, when, to which application of
/// which candidate on which position, the stage before and after, and the archive reason. The log only grows:
/// this type cannot change once made, the port only appends, and the database refuses UPDATE, DELETE and
/// TRUNCATE. <see cref="Sequence"/> is the order the entries were written in, also within one instant.
/// It holds <b>no free text and no personal data</b>: its only text is the candidate's business id, checked to be
/// one; the rationale lives beside it in <see cref="AuditRationale"/>, so the entry never needs to change.
/// <para>Since spec 0013 the log also records engine calls and engine provider set-up changes. Such an entry is about
/// no application: its application fields are empty (the database checks that they are all set for a decision and
/// all empty otherwise), and its provider, model and call figures live beside it in <see cref="AuditEngineDetail"/>.</para>
/// </summary>
public sealed partial class AuditLogEntry : ITenantOwned
{
    private AuditLogEntry()
    {
    }

    private AuditLogEntry(Guid id, Guid tenantId, Guid actorUserId, AuditAction action, DateTimeOffset at, Guid? applicationId, Guid? candidateId, string? candidateBusinessId, Guid? positionId, ApplicationStage? fromStage, ApplicationStage? toStage, ArchiveReason? archiveReason)
    {
        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        Action = action;
        At = at;
        ApplicationId = applicationId;
        CandidateId = candidateId;
        CandidateBusinessId = candidateBusinessId;
        PositionId = positionId;
        FromStage = fromStage;
        ToStage = toStage;
        ArchiveReason = archiveReason;
    }

    /// <summary>
    /// The entry for a decision on an application (spec 0011, Requirement 8). <paramref name="candidateBusinessId"/>
    /// must be an <c>A-NNNN</c> id, so no name or other text can be put in its place.
    /// </summary>
    public static AuditLogEntry ForApplication(Guid id, Guid actorUserId, JobApplication application, string candidateBusinessId, ApplicationDecision decision)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(decision);
        if (!BusinessIdPattern().IsMatch(candidateBusinessId))
        {
            throw new ArgumentException("An audit entry names a candidate by business id only.", nameof(candidateBusinessId));
        }

        if (!decision.Action.IsApplicationDecision())
        {
            throw new ArgumentException("An application entry records a decision on the application.", nameof(decision));
        }

        return new AuditLogEntry(
            id,
            application.TenantId,
            actorUserId,
            decision.Action,
            decision.At,
            application.Id,
            application.CandidateId,
            candidateBusinessId,
            application.PositionId,
            decision.From,
            decision.To,
            decision.Reason);
    }

    /// <summary>
    /// The entry for an engine call or an engine provider set-up change (spec 0013, Clarify, Audit): who, when and
    /// what only; the provider, the model and the call's figures go into its <see cref="AuditEngineDetail"/>.
    /// </summary>
    public static AuditLogEntry ForEngine(Guid id, Guid tenantId, Guid actorUserId, AuditAction action, DateTimeOffset at)
    {
        if (!action.IsEngineAction())
        {
            throw new ArgumentException("An engine entry records an engine action.", nameof(action));
        }

        return new AuditLogEntry(id, tenantId, actorUserId, action, at.ToUniversalTime(), null, null, null, null, null, null, null);
    }

    public Guid Id { get; }

    /// <summary>The order of writing, given by the database (an identity column): later entries have larger numbers.</summary>
    public long Sequence { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public AuditAction Action { get; }

    public DateTimeOffset At { get; }

    /// <summary>Set for an application decision; empty for an engine entry (spec 0013).</summary>
    public Guid? ApplicationId { get; }

    public Guid? CandidateId { get; }

    /// <summary><c>A-NNNN</c>: the candidate as logs and the audit log name them (docs/security.md, Logs).</summary>
    public string? CandidateBusinessId { get; }

    public Guid? PositionId { get; }

    public ApplicationStage? FromStage { get; }

    public ApplicationStage? ToStage { get; }

    public ArchiveReason? ArchiveReason { get; }

    [GeneratedRegex(@"^A-[0-9]{4,10}$", RegexOptions.CultureInvariant)]
    private static partial Regex BusinessIdPattern();
}
