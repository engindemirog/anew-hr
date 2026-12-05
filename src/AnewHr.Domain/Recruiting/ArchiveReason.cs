namespace AnewHr.Domain.Recruiting;

/// <summary>
/// Why HR archived an application (spec 0011, Clarify, Archive): a fixed list of reference data, each shown
/// through its resource key (<c>archiveReason.&lt;value&gt;</c>, BR-12a). Organizations cannot add their own yet
/// (backlog B-64). Stored by name.
/// </summary>
public enum ArchiveReason
{
    DoesNotMeetCriteria,
    CandidateWithdrew,
    NoResponse,
    OfferDeclined,
    PositionClosedOrFilled,
    Other,
}
