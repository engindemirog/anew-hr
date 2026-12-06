using AnewHr.Domain.Audit;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// A human decision on an application that changed it (spec 0011, BR-01): the action, the stage before and
/// after, the archive reason and the time. Every state change of <see cref="JobApplication"/> returns one, and
/// only the pipeline's one write path turns it into an audit log entry with its rationale (S1, S6): no stage
/// changes without an entry. Spec 0020: a forward move also carries its <see cref="MoveReason"/>; nothing else does.
/// </summary>
public sealed record ApplicationDecision(AuditAction Action, ApplicationStage From, ApplicationStage To, ArchiveReason? Reason, DateTimeOffset At, MoveReason? MoveReason = null)
{
    /// <summary>A move one stage towards <i>Outcome</i> (spec 0020, Clarify, Forward and back).</summary>
    public bool IsForwardMove => Action == AuditAction.ApplicationMoved && To > From;
}

/// <summary>Why an application refused a decision (spec 0011, Requirements 2–4); nothing was changed.</summary>
public enum ApplicationRefusal
{
    /// <summary>The move skips a stage, leaves the four stages, or targets the current stage.</summary>
    Transition,

    /// <summary>The application is archived: it is not moved or archived again.</summary>
    Archived,

    /// <summary>The application is not archived: there is nothing to restore.</summary>
    NotArchived,

    /// <summary>A forward move without a reason (spec 0020, Requirement 2).</summary>
    ReasonRequired,

    /// <summary>A reason not on the target stage's list, or a reason with a step back (spec 0020, Requirements 2 and 3).</summary>
    ReasonNotAllowed,
}

/// <summary>A decision the application does not allow in its state; nothing was changed.</summary>
public sealed class ApplicationDecisionRefusedException(ApplicationRefusal reason) : Exception($"The decision was refused: {reason}.")
{
    public ApplicationRefusal Reason { get; } = reason;
}
