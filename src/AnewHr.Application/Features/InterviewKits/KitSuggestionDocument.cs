using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>A suggestion's words once opened: the question and the listen-for line, as kept.</summary>
public sealed record KitSuggestionWords(string Question, string ListenFor)
{
    /// <summary>Engine text that may quote the CV: never in a log line (AC-9).</summary>
    public override string ToString() => nameof(KitSuggestionWords);
}

/// <summary>Raised when stored suggestion words do not open: an error, never other words.</summary>
public sealed class KitSuggestionUnreadableException : Exception
{
    public const string Code = "kit.unreadable";

    public KitSuggestionUnreadableException()
        : base("The stored suggestion does not open.")
    {
    }
}

/// <summary>The stored form of a suggestion's words before sealing (spec 0018): UTF-8 JSON <c>{V:1,Q,L}</c>.</summary>
public static class KitSuggestionDocument
{
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static byte[] Serialize(KitSuggestionWords words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return JsonSerializer.SerializeToUtf8Bytes(new Stored(FormatVersion, words.Question, words.ListenFor), Json);
    }

    public static KitSuggestionWords Deserialize(ReadOnlySpan<byte> document)
    {
        Stored? stored;
        try
        {
            stored = JsonSerializer.Deserialize<Stored>(document, Json);
        }
        catch (JsonException)
        {
            stored = null;
        }

        return stored is { V: FormatVersion, Q: { } question, L: { } listenFor }
            ? new KitSuggestionWords(question, listenFor)
            : throw new KitSuggestionUnreadableException();
    }

    private sealed record Stored(int V, string? Q, string? L)
    {
        public override string ToString() => nameof(Stored);
    }
}
