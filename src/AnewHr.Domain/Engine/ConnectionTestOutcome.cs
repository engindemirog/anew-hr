namespace AnewHr.Domain.Engine;

/// <summary>What a connection test found (spec 0013, Clarify, Connection test). Stored by name.</summary>
public enum ConnectionTestOutcome
{
    Connected,
    KeyRejected,
    ModelNotAvailable,
    Unreachable,
    RateLimited,
}
