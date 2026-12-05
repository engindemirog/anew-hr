using System.Text.RegularExpressions;
using AnewHr.Domain.Engine;

namespace AnewHr.Application.Common.Engine;

/// <summary>
/// One kind of engine call (spec 0013, Clarify, Answers; BR-05): its purpose, its instructions — fixed text of the
/// product, sent apart from the data — the version of those instructions (part of the engine version stamped on every
/// result), and the exact shape of its answer, <typeparamref name="TOutput"/>: a record whose JSON schema is sent to
/// the provider and checked again on every answer.
/// <para>
/// The instructions are sent unchanged as the system message, so they are never put together at run time (review M-1):
/// the constructor is internal, and a product task is a <c>static readonly</c> field of a static class in
/// <c>AnewHr.Application.Common.Engine.Tasks</c>, built from literals. Architecture rule A9 (PromptBoundaryTests) fails
/// the build on a task built anywhere else, on a task list that calls or reads anything (concatenation, interpolation,
/// formatting, lookups) and on a writable field. Anything that varies per call is the input, behind the prompt boundary.
/// </para>
/// </summary>
public sealed partial class EngineTask<TInput, TOutput>
    where TInput : IPromptInput
    where TOutput : class
{
    internal EngineTask(EnginePurpose purpose, string instructions, string instructionsVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instructions);
        if (!VersionPattern().IsMatch(instructionsVersion))
        {
            throw new ArgumentException("An instruction version is letters, digits, dots and dashes, at most 31.", nameof(instructionsVersion));
        }

        Purpose = purpose;
        Instructions = instructions;
        InstructionsVersion = instructionsVersion;
    }

    public EnginePurpose Purpose { get; }

    public string Instructions { get; }

    public string InstructionsVersion { get; }

    /// <summary>The answer's output limit; large enough that a shape-valid answer is not cut off.</summary>
    public int MaxOutputTokens { get; init; } = 16000;

    /// <summary>
    /// The reasoning effort asked of the model, or none for the provider's default. Thinking counts against
    /// <see cref="MaxOutputTokens"/>, so a lower effort leaves more of the limit to the answer (review round 1, M-1).
    /// </summary>
    public EngineEffort Effort { get; init; }

    [GeneratedRegex("^[0-9A-Za-z.-]{1,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
