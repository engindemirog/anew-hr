using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>Why questions cannot be suggested for an application now (spec 0018, Requirement 3): shown under the unavailable button.</summary>
public enum KitRefusal
{
    Archived,
    RetentionEnded,
    PositionNotOpen,
    NoAssessment,
    EvidenceDeleted,
    NoUncertain,

    /// <summary>Another request for the same application is running (its claim is younger than the claim lifetime; VERIFY r1 F-2).</summary>
    Running,
}

/// <summary>The conditions of Clarify, <i>When questions can be suggested</i>, in the order the screen names them.</summary>
public static class KitRefusals
{
    /// <summary>The first condition that fails, or none. The retention end day itself still allows it; any stage is allowed.</summary>
    public static KitRefusal? Of(MatchSubject subject, DateOnly today, OpenedAssessment? newest)
    {
        ArgumentNullException.ThrowIfNull(subject);
        return subject.Archived ? KitRefusal.Archived
            : RetentionEnded(subject, today) ? KitRefusal.RetentionEnded
            : subject.PositionStatus != PositionStatus.Open ? KitRefusal.PositionNotOpen
            : newest is null ? KitRefusal.NoAssessment
            : newest.Evidence != MatchEvidenceState.Present ? KitRefusal.EvidenceDeleted
            : UncertainRows.Of(newest.Rows).Count == 0 ? KitRefusal.NoUncertain
            : null;
    }

    /// <summary>After the retention end nothing of the kit is shown or recorded (Requirement 8); the end day itself still counts.</summary>
    public static bool RetentionEnded(MatchSubject subject, DateOnly today) => subject.RetentionEndsOn < today;

    public static string CodeOf(KitRefusal refusal) => refusal switch
    {
        KitRefusal.Archived => ConflictException.KitArchived,
        KitRefusal.RetentionEnded => ConflictException.KitRetentionEnded,
        KitRefusal.PositionNotOpen => ConflictException.KitPositionNotOpen,
        KitRefusal.NoAssessment => ConflictException.KitNoAssessment,
        KitRefusal.EvidenceDeleted => ConflictException.KitEvidenceDeleted,
        KitRefusal.Running => ConflictException.KitRunning,
        _ => ConflictException.KitNoUncertain,
    };

    /// <summary>The conditions every kit change and scorecard needs (Requirements 6 and 8): not archived, retention not ended.</summary>
    public static void RequireOpenRecord(MatchSubject subject, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (subject.Archived)
        {
            throw new ConflictException(ConflictException.KitArchived);
        }

        if (RetentionEnded(subject, today))
        {
            throw new ConflictException(ConflictException.KitRetentionEnded);
        }
    }
}
