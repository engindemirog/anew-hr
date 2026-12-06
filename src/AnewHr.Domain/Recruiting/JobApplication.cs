using AnewHr.Domain.Audit;
using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// A candidate on a position (spec 0010, Clarify, Applications): it starts in <see cref="ApplicationStage.Screening"/>,
/// masked, with the time HR added it. Spec 0011: HR moves it one stage at a time, archives it with a reason and
/// restores it; each change returns the <see cref="ApplicationDecision"/> the audit log records (BR-01, S6), and
/// nothing else changes its stage or archive state. Named <c>JobApplication</c>,
/// not <c>Application</c>: inside every <c>AnewHr.*</c> project that name resolves to the <c>AnewHr.Application</c>
/// namespace (Known traps, namespace shadowing; plan 0010, amendment A-2). The table is <c>applications</c>.
/// </summary>
public sealed class JobApplication : ITenantOwned
{
    private JobApplication()
    {
    }

    public static JobApplication Create(Guid id, Guid tenantId, Guid candidateId, Guid positionId, Guid createdByUserId, DateTimeOffset now) =>
        new()
        {
            Id = id,
            TenantId = tenantId,
            CandidateId = candidateId,
            PositionId = positionId,
            Stage = ApplicationStage.Screening,
            Masked = true,
            AppliedAt = now,
            CreatedByUserId = createdByUserId,
        };

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid CandidateId { get; private set; }

    public Guid PositionId { get; private set; }

    public ApplicationStage Stage { get; private set; }

    /// <summary>
    /// Always true in this slice: every view of an application shows the candidate's business id, never their
    /// name or contact data (BR-04, S2). Unmasking needs a human-approved interview decision (backlog B-59).
    /// </summary>
    public bool Masked { get; private set; }

    public DateTimeOffset AppliedAt { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    /// <summary>When the application last entered its stage by a move or a restore; none while it is still in the stage it was added in.</summary>
    public DateTimeOffset? StageChangedAt { get; private set; }

    /// <summary>When HR archived it; none while it is active (spec 0011, Requirement 3).</summary>
    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>Why HR archived it; set exactly while <see cref="ArchivedAt"/> is.</summary>
    public ArchiveReason? ArchiveReason { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    /// <summary>The time the application entered its current stage (the board's "In stage since").</summary>
    public DateTimeOffset InStageSince => StageChangedAt ?? AppliedAt;

    /// <summary>
    /// Moves the application one stage forward or back (spec 0011, Requirement 1). Refused when it is archived,
    /// or when <paramref name="to"/> is not the next or the previous stage: a skip, the current stage, or a value
    /// outside the four stages (Requirement 2). The masked flag stays: moving to Interview unmasks nothing (BR-04).
    /// Spec 0020: a forward move needs a <paramref name="reason"/> of the target stage's list
    /// (<see cref="ApplicationRefusal.ReasonRequired"/>, else <see cref="ApplicationRefusal.ReasonNotAllowed"/>); a step
    /// back takes none (<see cref="ApplicationRefusal.ReasonNotAllowed"/>) — its written rationale is the caller's rule.
    /// </summary>
    public ApplicationDecision Move(ApplicationStage to, MoveReason? reason, DateTimeOffset now)
    {
        if (IsArchived)
        {
            throw new ApplicationDecisionRefusedException(ApplicationRefusal.Archived);
        }

        if (!Enum.IsDefined(to) || Math.Abs((int)to - (int)Stage) != 1)
        {
            throw new ApplicationDecisionRefusedException(ApplicationRefusal.Transition);
        }

        bool forward = to > Stage;
        if (forward && reason is null)
        {
            throw new ApplicationDecisionRefusedException(ApplicationRefusal.ReasonRequired);
        }

        if (reason is { } given && (!forward || !MoveReasons.Allows(to, given)))
        {
            throw new ApplicationDecisionRefusedException(ApplicationRefusal.ReasonNotAllowed);
        }

        ApplicationStage from = Stage;
        Stage = to;
        StageChangedAt = now;
        return new ApplicationDecision(AuditAction.ApplicationMoved, from, to, null, now, reason);
    }

    /// <summary>
    /// Archives the application in its stage with a reason (Requirement 3): it keeps the stage and leaves the
    /// board's columns. Refused when it is already archived.
    /// </summary>
    public ApplicationDecision Archive(ArchiveReason reason, DateTimeOffset now)
    {
        if (IsArchived)
        {
            throw new ApplicationDecisionRefusedException(ApplicationRefusal.Archived);
        }

        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason), "Not an archive reason; the validator refuses it first.");
        }

        ArchivedAt = now;
        ArchiveReason = reason;
        return new ApplicationDecision(AuditAction.ApplicationArchived, Stage, Stage, reason, now);
    }

    /// <summary>
    /// Restores an archived application to the stage it was archived from (Requirement 4); it re-enters that
    /// stage now. Refused when it is not archived.
    /// </summary>
    public ApplicationDecision Restore(DateTimeOffset now)
    {
        if (!IsArchived)
        {
            throw new ApplicationDecisionRefusedException(ApplicationRefusal.NotArchived);
        }

        ArchivedAt = null;
        ArchiveReason = null;
        StageChangedAt = now;
        return new ApplicationDecision(AuditAction.ApplicationRestored, Stage, Stage, null, now);
    }
}
