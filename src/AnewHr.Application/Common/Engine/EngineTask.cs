using System.Text.RegularExpressions;
using AnewHr.Domain.Engine;

namespace AnewHr.Application.Common.Engine;

/// <summary>
/// One kind of engine call (spec 0013, Clarify, Answers; BR-05): its purpose, its instructions — fixed text of the
/// product, sent apart from the data — the version of those instructions (part of the engine version stamped on every
/// result), and the exact shape of its answer, <typeparamref name="TOutput"/>: a record whose JSON schema is sent to
/// the provider and checked again on every answer.
/// </summary>
public sealed partial class EngineTask<TInput, TOutput>
    where TInput : IPromptInput
    where TOutput : class
{
    public EngineTask(EnginePurpose purpose, string instructions, string instructionsVersion)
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

    [GeneratedRegex("^[0-9A-Za-z.-]{1,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
