namespace AnewHr.Domain.Engine;

/// <summary>
/// Why the engine was called (spec 0013, Clarify, Audit). Today only the connection test; the posting-to-criteria
/// converter (backlog B-47) and the match matrix (B-74) add theirs. Stored by name.
/// </summary>
public enum EnginePurpose
{
    ConnectionTest,
}
