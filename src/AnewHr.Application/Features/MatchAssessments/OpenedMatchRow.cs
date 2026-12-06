using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// One row of an application's newest match assessment with its evidence opened (spec 0018, plan amendment A-2): the
/// criterion, the verdict shown, the newest human verdict, the engine's explanation and the accepted passages. The only way
/// a stored explanation or passage reaches a prompt (<c>PromptText.FromMatchExplanation</c>, <c>FromMatchPassages</c>): it
/// is made only by <see cref="MatchAssessmentReading"/>, which opens the sealed evidence (architecture rule,
/// <c>InterviewKitPromptTests</c>). Its text form names the criterion and verdicts only.
/// </summary>
public sealed class OpenedMatchRow
{
    internal OpenedMatchRow(MatchCriterion criterion, int place, MatchVerdict shownVerdict, MatchVerdict? humanVerdict, MatchEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(criterion);
        ArgumentNullException.ThrowIfNull(evidence);
        Criterion = criterion;
        Place = place;
        ShownVerdict = shownVerdict;
        HumanVerdict = humanVerdict;
        Explanation = evidence.Explanation;
        Passages = evidence.Passages;
    }

    public MatchCriterion Criterion { get; }

    public Guid CriterionId => Criterion.Id;

    public CriterionType CriterionType => Criterion.Type;

    /// <summary>The criterion's place in the list the assessment read, from 1.</summary>
    public int Place { get; }

    public MatchVerdict ShownVerdict { get; }

    public MatchVerdict? HumanVerdict { get; }

    /// <summary>The verdict as a person sees it (spec 0018, Clarify, Which criteria get questions): the human's where present.</summary>
    public MatchVerdict VerdictAsSeen => HumanVerdict ?? ShownVerdict;

    public string Explanation { get; }

    public IReadOnlyList<AcceptedPassage> Passages { get; }

    public override string ToString() => $"{nameof(OpenedMatchRow)} {{ CriterionId = {CriterionId}, Shown = {ShownVerdict}, Human = {HumanVerdict} }}";
}

/// <summary>The newest assessment of an application, its CV, and its rows opened; none of them once its evidence is gone.</summary>
public sealed record OpenedAssessment(Guid AssessmentId, Guid CvId, MatchEvidenceState Evidence, IReadOnlyList<OpenedMatchRow> Rows)
{
    public override string ToString() => $"{nameof(OpenedAssessment)} {{ AssessmentId = {AssessmentId}, Evidence = {Evidence}, Rows = {Rows.Count} }}";
}
