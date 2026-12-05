namespace AnewHr.Domain.Audit;

/// <summary>The changes to a position's criteria that are put on record (spec 0009, Requirement 9).</summary>
public enum CriterionChangeKind
{
    Added,
    Edited,
    Moved,
    Removed,
}
