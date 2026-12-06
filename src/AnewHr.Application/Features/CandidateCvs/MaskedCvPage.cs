namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>
/// One page of a CV's <b>masked</b> evidence text as spec 0015 stored it (a PDF page, or the whole of a DOCX as section 1),
/// opened for the match matrix (spec 0016; S2, S7). The only way a CV's words reach a prompt
/// (<c>PromptText.FromMaskedCvEvidence</c>): it is made only by <see cref="CvReading.MaskedPagesAsync"/>, which opens the
/// masked evidence text and never the original file (architecture rule, <c>MatchAssessmentRulesTests</c>). Its text form
/// names the page and the length only.
/// </summary>
public sealed class MaskedCvPage
{
    internal MaskedCvPage(int number, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        Number = number;
        Text = text;
    }

    /// <summary>The page of a PDF, from 1; 1 for a DOCX.</summary>
    public int Number { get; }

    public string Text { get; }

    public override string ToString() => $"{nameof(MaskedCvPage)} {{ Number = {Number}, Length = {Text.Length} }}";
}

/// <summary>The masked evidence text of one CV upload: its id, whether its pages are numbered (a PDF) and its pages in order.</summary>
public sealed record MaskedCvText(Guid CvId, bool PagesNumbered, IReadOnlyList<MaskedCvPage> Pages)
{
    public override string ToString() => $"{nameof(MaskedCvText)} {{ CvId = {CvId}, Pages = {Pages.Count} }}";
}
