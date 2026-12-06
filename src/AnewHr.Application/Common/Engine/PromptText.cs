using System.Text.Json;
using System.Text.Json.Serialization;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.MatchAssessments;

namespace AnewHr.Application.Common.Engine;

/// <summary>The sources a <see cref="PromptText"/> may come from; each is added here by name (spec 0013, Clarify).</summary>
public enum PromptTextSource
{
    PostingText,
    CriterionText,
    CriterionNote,

    /// <summary>A page of a CV's masked evidence text, as spec 0015 stored it (spec 0016).</summary>
    MaskedCvEvidence,

    /// <summary>A language tag of the organization's grammar (spec 0006): the language explanations are written in (spec 0016).</summary>
    LanguageTag,

    /// <summary>The engine's explanation of a match matrix row, as spec 0016 stored it (spec 0018): reachable only from an opened row.</summary>
    MatchExplanation,
}

/// <summary>
/// A text that may reach a prompt (spec 0013, Clarify, The prompt boundary): only from a listed source, through its
/// named factory, never from an arbitrary <c>string</c>. A position's posting text, a criterion's text and note, a page
/// of a CV's masked evidence text — reachable only from spec 0015's stored masked text through <see cref="MaskedCvPage"/>,
/// never from a string or the original file (spec 0016) — and a language tag. Identity leaking through such a text itself
/// stays backlog B-3. The text form names the source and length only, never the content (it may reach a log line); in a
/// prompt it is written as a plain JSON string, as data.
/// </summary>
[JsonConverter(typeof(PromptTextJsonConverter))]
public sealed class PromptText
{
    private PromptText(PromptTextSource source, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Source = source;
        Text = text;
    }

    public static PromptText FromPostingText(string postingText) => new(PromptTextSource.PostingText, postingText);

    public static PromptText FromCriterionText(string criterionText) => new(PromptTextSource.CriterionText, criterionText);

    public static PromptText FromCriterionNote(string criterionNote) => new(PromptTextSource.CriterionNote, criterionNote);

    /// <summary>A page of a CV's masked evidence text (spec 0016): there is no <c>string</c> overload on purpose.</summary>
    public static PromptText FromMaskedCvEvidence(MaskedCvPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new(PromptTextSource.MaskedCvEvidence, page.Text);
    }

    /// <summary>
    /// The explanation of a match matrix row as spec 0016 stored and checked it (spec 0018, plan amendment A-2): only from
    /// an <see cref="OpenedMatchRow"/>, which only the matrix's reading makes by opening the sealed evidence. No <c>string</c> overload.
    /// </summary>
    public static PromptText FromMatchExplanation(OpenedMatchRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new(PromptTextSource.MatchExplanation, row.Explanation);
    }

    /// <summary>
    /// The accepted passages of a match matrix row (spec 0018): words of the masked CV evidence text the product found there
    /// (spec 0016), so they keep that source. Only from an <see cref="OpenedMatchRow"/>; no <c>string</c> overload.
    /// </summary>
    public static IReadOnlyList<PromptText> FromMatchPassages(OpenedMatchRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return [.. row.Passages.Select(p => new PromptText(PromptTextSource.MaskedCvEvidence, p.Text))];
    }

    /// <summary>A language tag, normalized; anything that is not a tag of spec 0006's grammar is refused.</summary>
    public static PromptText FromLanguageTag(string tag) =>
        Domain.Localization.LanguageTag.TryNormalize(tag, out string normalized)
            ? new(PromptTextSource.LanguageTag, normalized)
            : throw new ArgumentException("Not a language tag.", nameof(tag));

    public PromptTextSource Source { get; }

    public string Text { get; }

    public override string ToString() => $"{nameof(PromptText)} {{ Source = {Source}, Length = {Text.Length} }}";

    private sealed class PromptTextJsonConverter : JsonConverter<PromptText>
    {
        public override PromptText Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("A prompt text is only ever written into a prompt, never read back.");

        public override void Write(Utf8JsonWriter writer, PromptText value, JsonSerializerOptions options) => writer.WriteStringValue(value.Text);
    }
}
