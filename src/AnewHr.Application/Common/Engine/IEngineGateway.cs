namespace AnewHr.Application.Common.Engine;

/// <summary>
/// The one door every engine call of the product passes through (spec 0013, Requirement 7; S2, S7): it loads the
/// organization's own set-up and key (S4), sends the task's instructions and the prompt input as data apart from
/// them, accepts only an answer of the task's shape (re-asking at most twice), and appends one audit entry per call.
/// Nothing else may reach a provider (architecture rule A9).
/// </summary>
public interface IEngineGateway
{
    /// <summary>
    /// Never throws for a provider failure or an invalid answer: those are <i>Engine unavailable</i>. A cancellation
    /// by the caller is recorded (outcome <c>Cancelled</c>) and rethrown.
    /// </summary>
    Task<EngineResult<TOutput>> RunAsync<TInput, TOutput>(EngineTask<TInput, TOutput> task, TInput input, CancellationToken cancellationToken)
        where TInput : IPromptInput
        where TOutput : class;
}
