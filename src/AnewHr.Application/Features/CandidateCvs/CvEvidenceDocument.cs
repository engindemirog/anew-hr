using System.Text.Json;
using System.Text.Json.Serialization;
using AnewHr.Application.Common.Documents;

namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>
/// The stored form of a masked evidence text before it is sealed (spec 0015): its sections in order, each with its
/// number (a PDF's page), as UTF-8 JSON. Read back section by section, so a later evidence quote can name its page
/// (BR-02, B-74).
/// </summary>
public static class CvEvidenceDocument
{
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static byte[] Serialize(IReadOnlyList<CvSection> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        return JsonSerializer.SerializeToUtf8Bytes(new Stored(FormatVersion, [.. sections.Select(s => new StoredSection(s.Number, s.Text))]), Json);
    }

    /// <summary>The sections as stored; a value that is not this document is refused as unreadable.</summary>
    public static IReadOnlyList<CvSection> Deserialize(ReadOnlySpan<byte> document)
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

        if (stored is not { V: FormatVersion, Sections: { } sections } || sections.Any(s => s is null || s.T is null))
        {
            throw new Common.Errors.CvUnreadableException();
        }

        return [.. sections.Select(s => new CvSection(s.N, s.T!))];
    }

    private sealed record Stored(int V, List<StoredSection>? Sections)
    {
        public override string ToString() => nameof(Stored);
    }

    private sealed record StoredSection(int N, string? T)
    {
        public override string ToString() => nameof(StoredSection);
    }
}
