namespace AnewHr.Application.Common.Documents;

/// <summary>
/// One source part of a CV's text (spec 0015, Clarify, The masked evidence text; BR-02): a page of a PDF
/// (<see cref="Number"/> is the page, from 1), or the whole of a DOCX in paragraph order (one section, number 1, one
/// line per paragraph). Lines are separated by <c>\n</c>.
/// </summary>
public sealed record CvSection(int Number, string Text)
{
    /// <summary>CV text is personal data: never in a log line (AC-9).</summary>
    public override string ToString() => $"{nameof(CvSection)} {{ Number = {Number}, Length = {Text.Length} }}";
}
