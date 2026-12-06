using System.Text.Json;
using System.Text.Json.Serialization;
using AnewHr.Application.Common.Errors;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>The words of one row once opened: the engine's explanation and the accepted passages with their page.</summary>
public sealed record MatchEvidence(string Explanation, IReadOnlyList<AcceptedPassage> Passages)
{
    /// <summary>CV-derived words: never in a log line (AC-9).</summary>
    public override string ToString() => $"{nameof(MatchEvidence)} {{ Passages = {Passages.Count} }}";
}

/// <summary>The stored form of a row's evidence before it is sealed (spec 0016): UTF-8 JSON <c>{V:1,E,P:[{T,N}]}</c>.</summary>
public static class MatchEvidenceDocument
{
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static byte[] Serialize(MatchEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return JsonSerializer.SerializeToUtf8Bytes(new Stored(FormatVersion, evidence.Explanation, [.. evidence.Passages.Select(p => new StoredPassage(p.Text, p.Page))]), Json);
    }

    /// <summary>The evidence as stored; a value that is not this document is refused as unreadable.</summary>
    public static MatchEvidence Deserialize(ReadOnlySpan<byte> document)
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

        if (stored is not { V: FormatVersion, E: not null, P: { } passages } || passages.Any(p => p is null || p.T is null))
        {
            throw new MatchEvidenceUnreadableException();
        }

        return new MatchEvidence(stored.E, [.. passages.Select(p => new AcceptedPassage(p.T!, p.N))]);
    }

    private sealed record Stored(int V, string? E, List<StoredPassage>? P)
    {
        public override string ToString() => nameof(Stored);
    }

    private sealed record StoredPassage(string? T, int? N)
    {
        public override string ToString() => nameof(StoredPassage);
    }
}
