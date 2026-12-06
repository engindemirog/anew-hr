namespace AnewHr.Domain.Engine;

/// <summary>
/// Why the engine was called (spec 0013, Clarify, Audit): the connection test, the posting-to-criteria converter's
/// suggestions (spec 0014), and the match matrix (spec 0016). Stored by name.
/// </summary>
public enum EnginePurpose
{
    ConnectionTest,

    /// <summary>Criteria suggested from a position's posting text (spec 0014).</summary>
    CriteriaSuggestion,

    /// <summary>A candidate's masked CV assessed against a position's criteria (spec 0016).</summary>
    MatchAssessment,
}
