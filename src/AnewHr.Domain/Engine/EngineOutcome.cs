namespace AnewHr.Domain.Engine;

/// <summary>
/// How an engine call ended, as its audit entry records it (spec 0013, Clarify, Audit): it succeeded, or the engine
/// was unavailable for one reason (Clarify, Answers), or the caller cancelled it. Stored by name.
/// </summary>
public enum EngineOutcome
{
    Succeeded,
    NotConfigured,
    KeyRejected,
    ModelNotAvailable,
    Unreachable,
    RateLimited,
    TimeLimit,
    InvalidAnswer,
    Cancelled,
}
