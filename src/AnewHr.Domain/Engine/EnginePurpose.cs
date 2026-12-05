namespace AnewHr.Domain.Engine;

/// <summary>
/// Why the engine was called (spec 0013, Clarify, Audit): the connection test, and the posting-to-criteria converter's
/// suggestions (spec 0014); the match matrix (B-74) adds its own. Stored by name.
/// </summary>
public enum EnginePurpose
{
    ConnectionTest,

    /// <summary>Criteria suggested from a position's posting text (spec 0014).</summary>
    CriteriaSuggestion,
}
