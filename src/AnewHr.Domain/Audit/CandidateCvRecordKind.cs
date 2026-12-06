namespace AnewHr.Domain.Audit;

/// <summary>The changes to a candidate's CV that are put on record (spec 0015, Requirement 9).</summary>
public enum CandidateCvRecordKind
{
    Uploaded,
    Replaced,
    Removed,
}
