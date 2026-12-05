namespace AnewHr.Domain.Recruiting;

/// <summary>
/// Where a candidate came from (spec 0010, Clarify): not personal data; the funnel report needs it later.
/// No referrer is named: that would be a third person's data.
/// </summary>
public enum CandidateSource
{
    /// <summary>Sent their CV by e-mail.</summary>
    Email,
    Referral,
    JobBoard,
    Other,
}
