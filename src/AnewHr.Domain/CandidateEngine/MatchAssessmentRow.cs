using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// The verdict of one criterion in an assessment (spec 0016, Requirement 2): the engine's own verdict, kept for the record
/// (BR-10, the evaluation set), and the verdict shown, which is the engine's unless a <i>Met</i> or <i>Not met</i> was
/// left without any passage found in the CV — then it is shown <i>Uncertain</i> (BR-02, BR-03). How many of the engine's
/// passages were dropped is counted. No words of the CV are here (see <see cref="MatchAssessmentEvidence"/>).
/// </summary>
public sealed class MatchAssessmentRow : ITenantOwned
{
    private MatchAssessmentRow()
    {
    }

    internal MatchAssessmentRow(Guid assessmentId, Guid tenantId, Guid criterionId, int place, MatchVerdict engineVerdict, MatchVerdict shownVerdict, int passagesDropped)
    {
        if (!Enum.IsDefined(engineVerdict))
        {
            throw new ArgumentOutOfRangeException(nameof(engineVerdict));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(passagesDropped);
        AssessmentId = assessmentId;
        TenantId = tenantId;
        CriterionId = criterionId;
        Place = place;
        EngineVerdict = engineVerdict;
        ShownVerdict = shownVerdict;
        PassagesDropped = passagesDropped;
    }

    /// <summary>
    /// The verdict shown (Clarify, Evidence for every verdict): <i>Met</i> and <i>Not met</i> need at least one accepted
    /// passage, else they are shown <i>Uncertain</i>; <i>Uncertain</i> may stand without one.
    /// </summary>
    public static MatchVerdict ShownVerdictOf(MatchVerdict engineVerdict, int acceptedPassages) =>
        engineVerdict == MatchVerdict.Uncertain || acceptedPassages > 0 ? engineVerdict : MatchVerdict.Uncertain;

    public Guid AssessmentId { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid CriterionId { get; private set; }

    /// <summary>The criterion's place in the list the assessment read, from 1.</summary>
    public int Place { get; private set; }

    public MatchVerdict EngineVerdict { get; private set; }

    public MatchVerdict ShownVerdict { get; private set; }

    /// <summary>Shown <i>Uncertain</i> because the engine's passage was not found in the CV.</summary>
    public bool PassageNotFound => ShownVerdict != EngineVerdict;

    public int PassagesDropped { get; private set; }

    public override string ToString() => $"{nameof(MatchAssessmentRow)} {{ AssessmentId = {AssessmentId}, CriterionId = {CriterionId}, Shown = {ShownVerdict} }}";
}
