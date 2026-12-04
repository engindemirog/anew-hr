namespace AnewHr.Domain.Audit;

/// <summary>The changes to a position that are put on record (spec 0008, Requirement 10).</summary>
public enum PositionChangeKind
{
    Created,
    Edited,
    Opened,
    Closed,
    Reopened,
}
