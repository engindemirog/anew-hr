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
/// <para>Spec 0020: a forward move also holds its <see cref="MoveReason"/> (a code, never text), and a move of a bulk
/// move the <see cref="BulkMoveId"/> its batch shares. A note written with the move lives beside the entry as a
/// rationale does; a forward move without a note has none.</para>
/// </summary>
public sealed partial class AuditLogEntry : ITenantOwned
{
    private AuditLogEntry()
    {
    }

    private AuditLogEntry(Guid id, Guid tenantId, Guid actorUserId, AuditAction action, DateTimeOffset at, Guid? applicationId, Guid? candidateId, string? candidateBusinessId, Guid? positionId, ApplicationStage? fromStage, ApplicationStage? toStage, ArchiveReason? archiveReason, MoveReason? moveReason, Guid? bulkMoveId)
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
        MoveReason = moveReason;
        BulkMoveId = bulkMoveId;
    }

    /// <summary>
    /// The entry for a decision on an application (spec 0011, Requirement 8). <paramref name="candidateBusinessId"/>
    /// must be an <c>A-NNNN</c> id, so no name or other text can be put in its place. <paramref name="bulkMoveId"/> is
    /// given only for a forward move of a bulk move (spec 0020, Requirement 5).
    /// </summary>
    public static AuditLogEntry ForApplication(Guid id, Guid actorUserId, JobApplication application, string candidateBusinessId, ApplicationDecision decision, Guid? bulkMoveId = null)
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

        if (decision.MoveReason is not null && !decision.IsForwardMove)
        {
            throw new ArgumentException("Only a forward move carries a move reason.", nameof(decision));
        }

        if (bulkMoveId is not null && decision.MoveReason is null)
        {
            throw new ArgumentException("A bulk reference belongs to a forward move with its reason.", nameof(bulkMoveId));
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
            decision.Reason,
            decision.MoveReason,
            bulkMoveId);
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

        return new AuditLogEntry(id, tenantId, actorUserId, action, at.ToUniversalTime(), null, null, null, null, null, null, null, null, null);
    }

    /// <summary>
    /// The entry for an export of a position's applications (spec 0021, Clarify, Recorded): who, when and which position
    /// only — no application, candidate, stage or text; the counts go into its <see cref="AuditExportDetail"/>.
    /// </summary>
    public static AuditLogEntry ForExport(Guid id, Guid tenantId, Guid actorUserId, Guid positionId, DateTimeOffset at)
    {
        if (positionId == Guid.Empty)
        {
            throw new ArgumentException("An export entry names its position.", nameof(positionId));
        }

        return new AuditLogEntry(id, tenantId, actorUserId, AuditAction.ApplicationsExported, at.ToUniversalTime(), null, null, null, positionId, null, null, null, null, null);
    }

    /// <summary>
    /// The entry for an import of candidates from a CSV file (spec 0022, Clarify, Recorded): who, when and which position
    /// only — no application, candidate, stage, file name or value; the count goes into its <see cref="AuditImportDetail"/>,
    /// and each created candidate's and application's record of change names this entry.
    /// </summary>
    public static AuditLogEntry ForImport(Guid id, Guid tenantId, Guid actorUserId, Guid positionId, DateTimeOffset at)
    {
        if (positionId == Guid.Empty)
        {
            throw new ArgumentException("An import entry names its position.", nameof(positionId));
        }

        return new AuditLogEntry(id, tenantId, actorUserId, AuditAction.CandidatesImported, at.ToUniversalTime(), null, null, null, positionId, null, null, null, null, null);
    }

    public Guid Id { get; }

    /// <summary>The order of writing, given by the database (an identity column): later entries have larger numbers.</summary>
    public long Sequence { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public AuditAction Action { get; }

    public DateTimeOffset At { get; }

    /// <summary>Set for an application decision; empty for an engine entry (spec 0013), an export (spec 0021) and an import entry (spec 0022).</summary>
    public Guid? ApplicationId { get; }

    public Guid? CandidateId { get; }

    /// <summary><c>A-NNNN</c>: the candidate as logs and the audit log name them (docs/security.md, Logs).</summary>
    public string? CandidateBusinessId { get; }

    /// <summary>Set for an application decision, an export entry (spec 0021) and an import entry (spec 0022); empty for an engine entry.</summary>
    public Guid? PositionId { get; }

    public ApplicationStage? FromStage { get; }

    public ApplicationStage? ToStage { get; }

    public ArchiveReason? ArchiveReason { get; }

    /// <summary>Why a forward move was made (spec 0020); empty for every other entry, and for moves written before spec 0020.</summary>
    public MoveReason? MoveReason { get; }

    /// <summary>The batch a forward move was made in (spec 0020, Bulk move): shared by every entry of one bulk move; empty otherwise.</summary>
    public Guid? BulkMoveId { get; }

    [GeneratedRegex(@"^A-[0-9]{4,10}$", RegexOptions.CultureInvariant)]
    private static partial Regex BusinessIdPattern();
}
