using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>Why an application cannot be assessed now (spec 0016, Requirement 3): shown under the unavailable button.</summary>
public enum MatchRefusal
{
    Archived,
    RetentionEnded,
    PositionNotOpen,
    NoCriteria,
    NoCv,
    NoText,
}

/// <summary>The conditions of Clarify, <i>When it can run</i>, in the order the screen names them.</summary>
public static class MatchRefusals
{
    /// <summary>The first condition that fails, or none when the application may be assessed. The retention end day itself still allows it.</summary>
    public static MatchRefusal? Of(MatchSubject subject, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(subject);
        return subject.Archived ? MatchRefusal.Archived
            : subject.RetentionEndsOn < today ? MatchRefusal.RetentionEnded
            : subject.PositionStatus != PositionStatus.Open ? MatchRefusal.PositionNotOpen
            : subject.Criteria.Count == 0 ? MatchRefusal.NoCriteria
            : subject.Cv is null ? MatchRefusal.NoCv
            : subject.Cv.TextState != CvTextState.TextRead ? MatchRefusal.NoText
            : null;
    }

    public static string CodeOf(MatchRefusal refusal) => refusal switch
    {
        MatchRefusal.Archived => ConflictException.MatchArchived,
        MatchRefusal.RetentionEnded => ConflictException.MatchRetentionEnded,
        MatchRefusal.PositionNotOpen => ConflictException.MatchPositionNotOpen,
        MatchRefusal.NoCriteria => ConflictException.MatchNoCriteria,
        MatchRefusal.NoCv => ConflictException.MatchNoCv,
        _ => ConflictException.MatchNoText,
    };
}
