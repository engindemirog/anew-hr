namespace AnewHr.Application.Common.Engine;

/// <summary>Why the engine gave no answer (spec 0013, Clarify, Answers): shown to a human, never acted on (BR-01).</summary>
public enum EngineUnavailableReason
{
    NotConfigured,
    KeyRejected,
    ModelNotAvailable,
    Unreachable,
    RateLimited,
    TimeLimit,
    InvalidAnswer,
}

/// <summary>
/// The result of an engine call: the answer exactly as the provider gave it in the task's shape, or <i>Engine
/// unavailable</i> with its reason and no value. Nothing is ever filled in, defaulted or guessed (BR-05).
/// </summary>
public sealed record EngineResult<T>
{
    private EngineResult(T? value, EngineUnavailableReason? unavailable)
    {
        Value = value;
        Unavailable = unavailable;
    }

    public static EngineResult<T> Answered(T value) => new(value ?? throw new ArgumentNullException(nameof(value)), null);

    public static EngineResult<T> EngineUnavailable(EngineUnavailableReason reason) => new(default, reason);

    public T? Value { get; }

    public EngineUnavailableReason? Unavailable { get; }

    public bool IsAnswered => Unavailable is null;

    /// <summary>The answer is the provider's data: its text form says only whether there is one.</summary>
    public override string ToString() => IsAnswered ? "EngineResult { Answered }" : $"EngineResult {{ EngineUnavailable = {Unavailable} }}";
}
