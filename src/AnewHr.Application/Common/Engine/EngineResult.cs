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
/// unavailable</i> with its reason and no value. Nothing is ever filled in, defaulted or guessed (BR-05). An answer carries
/// the model and the engine version of the call that gave it (spec 0014), taken from the set-up that call used, so a set-up
/// changed meanwhile never stamps it wrongly.
/// </summary>
public sealed record EngineResult<T>
{
    private EngineResult(T? value, EngineUnavailableReason? unavailable, string? model, string? engineVersion)
    {
        Value = value;
        Unavailable = unavailable;
        Model = model;
        EngineVersion = engineVersion;
    }

    public static EngineResult<T> Answered(T value, string model, string engineVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(engineVersion);
        return new(value ?? throw new ArgumentNullException(nameof(value)), null, model, engineVersion);
    }

    public static EngineResult<T> EngineUnavailable(EngineUnavailableReason reason) => new(default, reason, null, null);

    public T? Value { get; }

    public EngineUnavailableReason? Unavailable { get; }

    public bool IsAnswered => Unavailable is null;

    /// <summary>The model that gave the answer; none when the engine was unavailable.</summary>
    public string? Model { get; }

    /// <summary>The engine version of the call that gave the answer (product version / instructions version); none when unavailable.</summary>
    public string? EngineVersion { get; }

    /// <summary>The answer is the provider's data: its text form says only whether there is one.</summary>
    public override string ToString() => IsAnswered ? "EngineResult { Answered }" : $"EngineResult {{ EngineUnavailable = {Unavailable} }}";
}
