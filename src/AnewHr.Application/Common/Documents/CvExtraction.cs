using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Documents;

/// <summary>
/// What reading a CV file gave (spec 0015, Requirement 1): its recognized format, its page count (a PDF only), its text
/// by source and whether that text is enough for the engine. The text is unmasked: it is held only while masking.
/// </summary>
public sealed record CvExtraction(CvFormat Format, int? PageCount, IReadOnlyList<CvSection> Sections, CvTextState TextState)
{
    /// <summary>Unmasked CV text: the text form names the format and counts only (AC-9).</summary>
    public override string ToString() => $"{nameof(CvExtraction)} {{ Format = {Format}, PageCount = {PageCount}, Sections = {Sections.Count}, TextState = {TextState} }}";
}
