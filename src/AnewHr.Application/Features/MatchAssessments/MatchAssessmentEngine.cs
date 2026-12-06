using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// What the match matrix sends to the engine (spec 0016, Requirement 1; S2, S7): the candidate's masked evidence text page
/// by page, each criterion of the position with its number in the list, text, type and verifiability note, and the
/// language explanations are written in. Nothing else: no name, contact data, business id, position title, posting
/// text, stage, other candidates or the original file. Prompt input parts only (A9).
/// </summary>
public sealed record MatchAssessmentInput(IReadOnlyList<MatchCvPageInput> CvPages, IReadOnlyList<MatchCriterionInput> Criteria, PromptText ExplanationLanguage) : IPromptInput
{
    public static MatchAssessmentInput Of(MaskedCvText cv, IReadOnlyList<MatchCriterion> criteria, string explanationLanguage)
    {
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(criteria);
        return new(
            [.. cv.Pages.Select(p => new MatchCvPageInput(p.Number, PromptText.FromMaskedCvEvidence(p)))],
            [.. criteria.Select((c, i) => new MatchCriterionInput(i + 1, PromptText.FromCriterionText(c.Text), c.Type, PromptText.FromCriterionNote(c.Note)))],
            PromptText.FromLanguageTag(explanationLanguage));
    }

    // Lengths and counts only: never the CV's words or the criteria (AC-9).
    public override string ToString() => $"{nameof(MatchAssessmentInput)} {{ CvPages = {CvPages.Count}, Criteria = {Criteria.Count} }}";
}

/// <summary>One page of the masked CV text in the prompt: its number and its text.</summary>
public sealed record MatchCvPageInput(int Page, PromptText Text) : IPromptInput
{
    public override string ToString() => $"{nameof(MatchCvPageInput)} {{ Page = {Page}, Text = {Text} }}";
}

/// <summary>One criterion in the prompt: its number in the list (from 1), text, type and verifiability note.</summary>
public sealed record MatchCriterionInput(int Number, PromptText Text, CriterionType Type, PromptText Note) : IPromptInput
{
    public override string ToString() => $"{nameof(MatchCriterionInput)} {{ Number = {Number}, Type = {Type} }}";
}

/// <summary>A criterion as the matrix reads it: id, text, type and note, in the position's order.</summary>
public sealed record MatchCriterion(Guid Id, string Text, CriterionType Type, string Note)
{
    public override string ToString() => $"{nameof(MatchCriterion)} {{ Id = {Id}, Type = {Type} }}";
}

/// <summary>
/// The engine's answer, exactly in this shape or not at all (spec 0013's strict reader), and then only if it fits its
/// input (<see cref="IAnswerCheck{TInput}"/>; spec 0016, Clarify, Evidence for every verdict): exactly one row per
/// criterion, each criterion number of the input once and no other, and every explanation 1 to 500 characters (code
/// points) and not blank; and no explanation holding an invisible character or repeating five consecutive words of the
/// masked CV outside its row's accepted passages (AC-7, <see cref="ExplanationQuoteCheck"/>). A passage that fails does
/// not make the answer invalid: each is checked against the CV on its own and dropped (<see cref="PassageMatcher"/>).
/// </summary>
public sealed record MatchAssessmentAnswer(IReadOnlyList<MatchAnswerRow> Rows) : IAnswerCheck<MatchAssessmentInput>
{
    public const int ExplanationMaxLength = 500;

    public bool Satisfies(MatchAssessmentInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Covers(input.Criteria.Count) && !QuotesOutsidePassages(input);
    }

    /// <summary>
    /// Whether an explanation holds an invisible character or repeats the masked CV's words outside its row's accepted
    /// passages (AC-7, <see cref="ExplanationQuoteCheck"/>; either makes the answer invalid): the passages are checked first, exactly as the store will check them
    /// (<see cref="PassageMatcher"/>), and only those accepted may be echoed.
    /// </summary>
    public bool QuotesOutsidePassages(MatchAssessmentInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        CvSection[] pages = [.. input.CvPages.Select(p => new CvSection(p.Page, p.Text.Text))];
        // Both indexes are built once per answer and passed to every row (review round 2, L-3).
        PassageIndex passages = PassageMatcher.Index(pages);
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(pages.Select(p => p.Text));
        return Rows.Any(row => cv.Check(row.Explanation, PassageMatcher.Check(row.Passages, passages, pagesNumbered: true).Accepted.Select(p => p.Text)) != ExplanationFault.None);
    }

    /// <summary>The coverage and length rule for <paramref name="criteriaCount"/> criteria numbered 1 to n.</summary>
    public bool Covers(int criteriaCount)
    {
        if (Rows is null || Rows.Count != criteriaCount)
        {
            return false;
        }

        var seen = new HashSet<int>();
        foreach (MatchAnswerRow row in Rows)
        {
            if (row is null || row.CriterionNumber < 1 || row.CriterionNumber > criteriaCount || !seen.Add(row.CriterionNumber)
                || !Enum.IsDefined(row.Verdict) || row.Passages is null || row.Passages.Any(p => p is null)
                || string.IsNullOrWhiteSpace(row.Explanation) || row.Explanation.EnumerateRunes().Count() > ExplanationMaxLength)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The row of a criterion number; the answer has passed <see cref="Covers"/>.</summary>
    public MatchAnswerRow RowOf(int criterionNumber) => Rows.Single(r => r.CriterionNumber == criterionNumber);

    /// <summary>Engine content: the text form counts the rows only.</summary>
    public override string ToString() => $"{nameof(MatchAssessmentAnswer)} {{ Rows = {Rows?.Count ?? 0} }}";
}

/// <summary>One row of the answer: the criterion's number, the verdict (<c>met</c>, <c>notMet</c>, <c>uncertain</c>), the explanation and the passages quoted.</summary>
public sealed record MatchAnswerRow(int CriterionNumber, MatchVerdict Verdict, string Explanation, IReadOnlyList<string> Passages)
{
    public override string ToString() => $"{nameof(MatchAnswerRow)} {{ CriterionNumber = {CriterionNumber}, Verdict = {Verdict}, Passages = {Passages?.Count ?? 0} }}";
}
