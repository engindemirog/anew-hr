namespace AnewHr.Application.Common.Engine;

/// <summary>
/// An answer whose shape alone does not make it an answer to <i>this</i> input (spec 0016, Requirement 2; BR-05): after
/// the strict reading, the gateway asks <see cref="Satisfies"/>; false is an invalid answer, re-asked within the three
/// attempts, then <i>Engine unavailable — invalid answer</i>. Nothing is repaired or filled in.
/// </summary>
public interface IAnswerCheck<in TInput>
    where TInput : IPromptInput
{
    bool Satisfies(TInput input);
}
