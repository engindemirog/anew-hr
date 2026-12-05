using AnewHr.Application.Common.Engine;

namespace AnewHr.Application.Common.Errors;

/// <summary>
/// The engine gave no answer (spec 0014, Requirement 4, AC-7): the reason is shown to a human, nothing is stored and
/// nothing is decided on it (BR-01, BR-05). The API answers 503 <c>engine-unavailable</c> with the reason's name.
/// </summary>
public sealed class EngineUnavailableException(EngineUnavailableReason reason) : Exception($"Engine unavailable: {reason}.")
{
    public const string Code = "engine-unavailable";

    public EngineUnavailableReason Reason { get; } = reason;
}
