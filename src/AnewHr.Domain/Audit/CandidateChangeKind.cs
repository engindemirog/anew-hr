namespace AnewHr.Domain.Audit;

/// <summary>The changes to a candidate that are put on record (spec 0010, Requirement 9).</summary>
public enum CandidateChangeKind
{
    Created,
    ConsentRecorded,
}
