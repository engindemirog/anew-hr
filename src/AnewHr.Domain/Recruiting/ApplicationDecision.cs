using AnewHr.Domain.Audit;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// A human decision on an application that changed it (spec 0011, BR-01): the action, the stage before and
/// after, the archive reason and the time. Every state change of <see cref="JobApplication"/> returns one, and
/// only the pipeline's one write path turns it into an audit log entry with its rationale (S1, S6): no stage
/// changes without an entry.
/// </summary>
public sealed record ApplicationDecision(AuditAction Action, ApplicationStage From, ApplicationStage To, ArchiveReason? Reason, DateTimeOffset At);

/// <summary>Why an application refused a decision (spec 0011, Requirements 2–4); nothing was changed.</summary>
public enum ApplicationRefusal
{
    /// <summary>The move skips a stage, leaves the four stages, or targets the current stage.</summary>
    Transition,

    /// <summary>The application is archived: it is not moved or archived again.</summary>
    Archived,

    /// <summary>The application is not archived: there is nothing to restore.</summary>
    NotArchived,
}

/// <summary>A decision the application does not allow in its state; nothing was changed.</summary>
public sealed class ApplicationDecisionRefusedException(ApplicationRefusal reason) : Exception($"The decision was refused: {reason}.")
{
    public ApplicationRefusal Reason { get; } = reason;
}
