using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnewHr.Application.Common.Engine;

/// <summary>The sources a <see cref="PromptText"/> may come from; each is added here by name (spec 0013, Clarify).</summary>
public enum PromptTextSource
{
    PostingText,
    CriterionText,
    CriterionNote,
}

/// <summary>
/// A text that may reach a prompt (spec 0013, Clarify, The prompt boundary): only from a listed source, through its
/// named factory, never from an arbitrary <c>string</c>. Today a position's posting text, a criterion's text and a
/// criterion's note; evidence passages are added later, each by name (backlog B-74). Identity leaking through such a
/// text itself stays backlog B-3. The text form names the source and length only, never the content (it may reach a
/// log line); in a prompt it is written as a plain JSON string, as data.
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
