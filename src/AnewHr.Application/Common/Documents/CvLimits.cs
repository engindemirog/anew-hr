using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Documents;

/// <summary>
/// The limits a CV file is checked against before it is kept (spec 0015, Limits). One instance serves the product;
/// a test builds its own with a lowered <see cref="ReadTimeLimit"/> to prove the refusal path (AC-2).
/// </summary>
public sealed record CvLimits
{
    public static readonly CvLimits Default = new();

    /// <summary>The largest file: 5 MB.</summary>
    public int MaxFileBytes { get; init; } = CandidateCv.MaxSizeBytes;

    /// <summary>The most pages of a PDF: 20.</summary>
    public int MaxPages { get; init; } = CandidateCv.MaxPages;

    /// <summary>The most characters (Unicode code points) the text read may have: 100,000.</summary>
    public int MaxTextCharacters { get; init; } = 100_000;

    /// <summary>A DOCX may not expand past 25 MB in total.</summary>
    public long MaxUnpackedBytes { get; init; } = 25L * 1024 * 1024;

    /// <summary>A DOCX may hold at most 1,000 entries.</summary>
    public int MaxArchiveEntries { get; init; } = 1_000;

    /// <summary>No DOCX entry may expand more than 100 times its packed size.</summary>
    public int MaxExpansionRatio { get; init; } = 100;

    /// <summary>
    /// A PDF's compressed streams may inflate to at most 50 MB in total (fix round 1, review M-1): PdfPig sets no limit, and
    /// a 1 MB file can inflate to 1 GB.
    /// </summary>
    public long MaxPdfInflatedBytes { get; init; } = 50L * 1024 * 1024;

    /// <summary>A PDF's dictionaries and arrays may nest at most 100 deep (fix round 1, review M-1).</summary>
    public int MaxPdfNestingDepth { get; init; } = 100;

    /// <summary>Reading stops after 10 seconds and the file is refused.</summary>
    public TimeSpan ReadTimeLimit { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Below 50 letters or digits the CV has no text the engine could use.</summary>
    public int MinLettersOrDigits { get; init; } = 50;
}
