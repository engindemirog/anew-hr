using AnewHr.Domain.Audit;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// What one criteria change did (spec 0009, Requirement 9): which criterion, the kind, and its type and
/// place before and after. None before an addition, none after a removal. It holds no free text.
/// </summary>
public readonly record struct CriterionChange(
    Guid CriterionId,
    CriterionChangeKind Kind,
    CriterionType? TypeBefore,
    CriterionType? TypeAfter,
    int? PlaceBefore,
    int? PlaceAfter);

/// <summary>Why the position refused a criteria change (spec 0009, Requirements 2–5).</summary>
public enum CriteriaRefusal
{
    /// <summary>Only a draft's criteria change.</summary>
    NotDraft,

    /// <summary>The position already has <see cref="Position.MaxCriteria"/> criteria.</summary>
    Limit,

    /// <summary>Another criterion of the position has the same text, ignoring case and surrounding spaces.</summary>
    Duplicate,

    /// <summary>The first criterion does not move up, nor the last down.</summary>
    CannotMove,

    /// <summary>No criterion with this id is on the position's list.</summary>
    NotFound,
}

/// <summary>A criteria change the position does not allow; nothing was changed.</summary>
public sealed class CriteriaChangeRefusedException(CriteriaRefusal reason) : Exception($"The criteria change was refused: {reason}.")
{
    public CriteriaRefusal Reason { get; } = reason;
}

/// <summary>One place towards the top of the list (up) or the bottom (down).</summary>
public enum MoveDirection
{
    Up,
    Down,
}
