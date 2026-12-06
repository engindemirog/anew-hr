using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// One engine assessment of an application's CV against its position's criteria (spec 0016, Requirement 5; BR-10):
/// which application, the CV upload it read, the criteria revision it read, the model and engine version that answered,
/// the language its explanations were asked in, who asked and when, and one row per criterion. Stored once and never
/// changed (the table is append-only). Its CV-derived words — passages and explanations — are not here: they are sealed
/// in <see cref="MatchAssessmentEvidence"/>, which goes with the CV it came from (S3). The newest assessment of an
/// application (highest <see cref="Sequence"/>) is the one shown.
/// </summary>
public sealed class MatchAssessment : ITenantOwned
{
    public const int ModelMaxLength = 64;
    public const int EngineVersionMaxLength = 128;
    public const int ExplanationLanguageMaxLength = 16;

    private readonly List<MatchAssessmentRow> _rows = [];

    private MatchAssessment()
    {
        Model = EngineVersion = ExplanationLanguage = string.Empty;
    }

    public static MatchAssessment Create(
        Guid id,
        Guid tenantId,
        Guid applicationId,
        Guid cvId,
        int criteriaRevision,
        string model,
        string engineVersion,
        string explanationLanguage,
        Guid requestedByUserId,
        DateTimeOffset requestedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(engineVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(explanationLanguage);
        return new MatchAssessment
        {
            Id = id,
            TenantId = tenantId,
            ApplicationId = applicationId,
            CvId = cvId,
            CriteriaRevision = criteriaRevision,
            Model = model,
            EngineVersion = engineVersion,
            ExplanationLanguage = explanationLanguage,
            RequestedByUserId = requestedByUserId,
            RequestedAt = requestedAt.ToUniversalTime(),
        };
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid ApplicationId { get; private set; }

    /// <summary>The CV upload it read (spec 0015's id per upload). No foreign key: the CV may be gone, the record stays.</summary>
    public Guid CvId { get; private set; }

    /// <summary>The position's criteria revision it read (B-46).</summary>
    public int CriteriaRevision { get; private set; }

    public string Model { get; private set; }

    /// <summary>Product version / instructions version of the call that answered.</summary>
    public string EngineVersion { get; private set; }

    /// <summary>The language tag the explanations were asked in: the asker's (BR-12d).</summary>
    public string ExplanationLanguage { get; private set; }

    public Guid RequestedByUserId { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>Gives the assessments of one application their order (database identity): the highest is the newest.</summary>
    public long Sequence { get; private set; }

    /// <summary>One row per criterion, in the criteria's order.</summary>
    public IReadOnlyList<MatchAssessmentRow> Rows => [.. _rows.OrderBy(r => r.Place)];

    /// <summary>Adds the row of a criterion; each criterion once.</summary>
    public MatchAssessmentRow AddRow(Guid criterionId, MatchVerdict engineVerdict, int acceptedPassages, int passagesDropped)
    {
        if (_rows.Any(r => r.CriterionId == criterionId))
        {
            throw new InvalidOperationException("An assessment has one row per criterion.");
        }

        var row = new MatchAssessmentRow(Id, TenantId, criterionId, _rows.Count + 1, engineVerdict, MatchAssessmentRow.ShownVerdictOf(engineVerdict, acceptedPassages), passagesDropped);
        _rows.Add(row);
        return row;
    }

    public override string ToString() => $"{nameof(MatchAssessment)} {{ Id = {Id}, ApplicationId = {ApplicationId}, Rows = {_rows.Count} }}";
}
