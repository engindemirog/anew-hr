using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// The CV-derived words of one row (spec 0016, Clarify, Stored as made; S3): its explanation and accepted passages with
/// their page, sealed with a key outside the database and bound to the organization, the assessment and the criterion.
/// Never changed; deleted with the CV upload it came from (<see cref="CvId"/>, a cascade), so the CV's words never outlive
/// the CV. Its row stays (verdicts are content-free) but is no longer shown (BR-02).
/// </summary>
public sealed class MatchAssessmentEvidence : ITenantOwned
{
    private MatchAssessmentEvidence()
    {
        Sealed = [];
    }

    public MatchAssessmentEvidence(Guid assessmentId, Guid tenantId, Guid criterionId, Guid cvId, byte[] sealedValue)
    {
        ArgumentNullException.ThrowIfNull(sealedValue);
        AssessmentId = assessmentId;
        TenantId = tenantId;
        CriterionId = criterionId;
        CvId = cvId;
        Sealed = sealedValue;
    }

    public Guid AssessmentId { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid CriterionId { get; private set; }

    /// <summary>The CV upload the words came from; deleting that CV deletes this row.</summary>
    public Guid CvId { get; private set; }

    public byte[] Sealed { get; private set; }

    public override string ToString() => $"{nameof(MatchAssessmentEvidence)} {{ AssessmentId = {AssessmentId}, CriterionId = {CriterionId} }}";
}
