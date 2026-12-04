namespace AnewHr.Domain.Recruiting;

/// <summary>
/// Spec 0008, Clarify (Statuses): Draft → Open → Closed, Closed → Open again, and Draft → Closed.
/// Nothing returns to Draft.
/// </summary>
public enum PositionStatus
{
    Draft,
    Open,
    Closed,
}
