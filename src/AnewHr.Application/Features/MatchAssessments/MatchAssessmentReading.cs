using System.Security.Cryptography;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Common.Services;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// What HR and the position's Hiring Manager read of an application's matrix (spec 0016, Requirements 2, 5–8; closes
/// B-96): through the row rule (a position not naming the Hiring Manager is not found), the newest assessment with its
/// rows, passages and explanations opened, and the newest human verdict of each row. After the retention end, or once the
/// CV it read was replaced or removed, no verdict, passage or explanation is shown (BR-02). Evidence that does not open is
/// an error, never other words; the log names the business id only.
/// </summary>
public sealed partial class MatchAssessmentReading(
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    IMatchAssessmentRepository assessments,
    IMatchEvidenceSealer sealer,
    IStaffDirectory staff,
    IProductVersionProvider productVersion,
    TimeProvider clock,
    ILogger<MatchAssessmentReading> logger)
{
    /// <summary>The engine version an assessment asked now would carry.</summary>
    public string CurrentEngineVersion => EngineVersions.Of(productVersion.Version, MatchAssessmentTasks.Assess.InstructionsVersion);

    public async Task<MatchAssessmentView> ViewAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        MatchSubject subject = await subjects.FindAsync(applicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        return await ViewOfAsync(subject, cancellationToken);
    }

    /// <summary>
    /// The card of an application already found through the row rule. Spec 0017's comparison reads every column through
    /// this one method, so a comparison cell can never show other words or another verdict than the card.
    /// </summary>
    internal async Task<MatchAssessmentView> ViewOfAsync(MatchSubject subject, CancellationToken cancellationToken)
    {
        DateOnly today = CandidateDates.Today(clock);
        MatchAssessment? newest = await assessments.NewestAsync(subject.ApplicationId, cancellationToken);
        return new MatchAssessmentView(
            subject.ApplicationId,
            subject.CandidateBusinessId,
            MatchRefusals.Of(subject, today),
            newest is null ? null : await DetailsAsync(subject, newest, subject.RetentionEndsOn < today, cancellationToken));
    }

    private async Task<MatchAssessmentDetails> DetailsAsync(MatchSubject subject, MatchAssessment assessment, bool retentionEnded, CancellationToken cancellationToken)
    {
        IReadOnlyList<MatchAssessmentEvidence> stored = retentionEnded ? [] : await assessments.EvidenceAsync(assessment.Id, cancellationToken);
        MatchEvidenceState state = retentionEnded ? MatchEvidenceState.RetentionEnded
            : stored.Count > 0 ? MatchEvidenceState.Present
            : subject.Cv is null ? MatchEvidenceState.CvRemoved
            : MatchEvidenceState.CvReplaced;
        IReadOnlyList<StoredHumanVerdict> verdicts = state == MatchEvidenceState.Present ? await assessments.NewestHumanVerdictsAsync(assessment.Id, cancellationToken) : [];
        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync([.. verdicts.Select(v => v.ActorUserId).Append(assessment.RequestedByUserId).Distinct()], cancellationToken);
        List<MatchRowView> rows = [];
        MatchSummaryView? summary = null;
        if (state == MatchEvidenceState.Present)
        {
            IReadOnlyDictionary<Guid, MatchCriterion> criteria = await subjects.CriteriaAsync([.. assessment.Rows.Select(r => r.CriterionId)], cancellationToken);
            Dictionary<Guid, MatchAssessmentEvidence> evidence = stored.ToDictionary(e => e.CriterionId);
            Dictionary<Guid, StoredHumanVerdict> human = verdicts.ToDictionary(v => v.CriterionId);
            foreach (MatchAssessmentRow row in assessment.Rows)
            {
                MatchCriterion criterion = criteria[row.CriterionId];
                MatchEvidence words = Open(subject, assessment, evidence[row.CriterionId]);
                HumanVerdictView? person = human.TryGetValue(row.CriterionId, out StoredHumanVerdict? h)
                    ? new HumanVerdictView(h.Verdict, h.Note, names.GetValueOrDefault(h.ActorUserId, string.Empty), h.At)
                    : null;
                rows.Add(new MatchRowView(
                    row.CriterionId, row.Place, criterion.Text, criterion.Type, row.ShownVerdict, row.PassageNotFound, words.Explanation,
                    [.. words.Passages.Select(p => new MatchPassageView(p.Text, p.Page))], person));
            }

            MatchVerdict Counted(MatchRowView r) => r.HumanVerdict?.Verdict ?? r.Verdict;
            summary = new MatchSummaryView(
                rows.Count(r => Counted(r) == MatchVerdict.Met), rows.Count, rows.Count(r => Counted(r) == MatchVerdict.Uncertain), rows.Count(r => r.HumanVerdict is not null));
        }

        return new MatchAssessmentDetails(
            assessment.Id,
            assessment.Model,
            assessment.EngineVersion,
            assessment.EngineVersion != CurrentEngineVersion,
            assessment.RequestedAt,
            names.GetValueOrDefault(assessment.RequestedByUserId, string.Empty),
            state,
            summary,
            rows);
    }

    /// <summary>
    /// The newest assessment of <paramref name="subject"/> with its rows opened (spec 0018, plan amendment A-2): each row's
    /// criterion, shown verdict, newest human verdict, explanation and accepted passages. None when the application was
    /// never assessed; no rows once its evidence was deleted with the CV. The caller has found the subject in the person's
    /// scope and decides on the retention end.
    /// </summary>
    public async Task<OpenedAssessment?> OpenNewestAsync(MatchSubject subject, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subject);
        MatchAssessment? newest = await assessments.NewestAsync(subject.ApplicationId, cancellationToken);
        if (newest is null)
        {
            return null;
        }

        IReadOnlyList<MatchAssessmentEvidence> stored = await assessments.EvidenceAsync(newest.Id, cancellationToken);
        if (stored.Count == 0)
        {
            return new OpenedAssessment(newest.Id, newest.CvId, subject.Cv is null ? MatchEvidenceState.CvRemoved : MatchEvidenceState.CvReplaced, []);
        }

        IReadOnlyList<StoredHumanVerdict> verdicts = await assessments.NewestHumanVerdictsAsync(newest.Id, cancellationToken);
        IReadOnlyDictionary<Guid, MatchCriterion> criteria = await subjects.CriteriaAsync([.. newest.Rows.Select(r => r.CriterionId)], cancellationToken);
        Dictionary<Guid, MatchAssessmentEvidence> evidence = stored.ToDictionary(e => e.CriterionId);
        Dictionary<Guid, MatchVerdict> human = verdicts.ToDictionary(v => v.CriterionId, v => v.Verdict);
        List<OpenedMatchRow> rows = [];
        foreach (MatchAssessmentRow row in newest.Rows)
        {
            rows.Add(new OpenedMatchRow(
                criteria[row.CriterionId], row.Place, row.ShownVerdict, human.TryGetValue(row.CriterionId, out MatchVerdict h) ? h : null, Open(subject, newest, evidence[row.CriterionId])));
        }

        return new OpenedAssessment(newest.Id, newest.CvId, MatchEvidenceState.Present, rows);
    }

    private MatchEvidence Open(MatchSubject subject, MatchAssessment assessment, MatchAssessmentEvidence evidence)
    {
        try
        {
            return MatchEvidenceDocument.Deserialize(sealer.Open(evidence.Sealed, new MatchEvidenceBinding(evidence.TenantId, assessment.Id, evidence.CriterionId)));
        }
        catch (Exception exception) when (exception is CryptographicException or MatchEvidenceUnreadableException)
        {
            LogUnreadable(logger, assessment.Id, subject.CandidateBusinessId);
            throw new MatchEvidenceUnreadableException();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The stored evidence of match assessment {AssessmentId} (candidate {CandidateBusinessId}) does not open")]
    private static partial void LogUnreadable(ILogger logger, Guid assessmentId, string candidateBusinessId);
}
