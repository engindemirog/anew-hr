using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.CandidateSummaries;

/// <summary>What the composer lays out below the head: the glance, the two lists, the blocks and the interviews.</summary>
public sealed record SummaryContent(
    SummaryGlanceView Glance, IReadOnlyList<Guid> StillOpen, IReadOnlyList<Guid> FindingsDiffer, IReadOnlyList<SummaryBlockView> Blocks, IReadOnlyList<SummaryInterviewView> Interviews)
{
    public override string ToString() => $"{nameof(SummaryContent)} {{ Blocks = {Blocks.Count}, Interviews = {Interviews.Count} }}";
}

/// <summary>
/// Lays out a Candidate summary from stored records by fixed rules (spec 0019, Clarify): the same records give the same
/// summary. Pure — no read, no engine, no clock. It never weighs a source: there is no tally, majority, score or order by
/// verdict or finding (BR-01).
/// <list type="bullet">
/// <item><b>Blocks:</b> every <i>Must-have</i>, then every <i>Nice-to-have</i>, each group in the position's order (as spec 0017).
/// A block's CV evidence is spec 0017's cell of the card's own row (<see cref="ComparisonCells.Of"/>); none when the
/// assessment's evidence is not stored or the assessment did not read the criterion.</item>
/// <item><b>Still open:</b> the effective verdict is <i>Uncertain</i> or none is shown, and no shown scorecard records
/// <i>Met</i> or <i>Not met</i> for the criterion.</item>
/// <item><b>Findings differ:</b> among the effective verdict and the shown scorecards' findings both a <i>Met</i> and a
/// <i>Not met</i> appear. An engine verdict a person overrode is not itself a source (the person's verdict answers it).</item>
/// <item><b>Scorecards</b> newest first (ties by id), never by what they found; one recorded before the newest assessment
/// was made is marked so, on its line and on its findings.</item>
/// </list>
/// </summary>
public static class SummaryComposer
{
    public static SummaryContent Compose(
        IReadOnlyList<MatchCriterion> criteria,
        MatchAssessmentDetails? assessment,
        IReadOnlyList<InterviewKitQuestion> questions,
        IReadOnlyList<StoredScorecard> scorecards,
        IReadOnlyDictionary<Guid, string> names)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(scorecards);
        ArgumentNullException.ThrowIfNull(names);

        bool evidenceShown = assessment is { Evidence: MatchEvidenceState.Present };
        Dictionary<Guid, MatchRowView> rows = evidenceShown ? assessment!.Rows.ToDictionary(r => r.CriterionId) : [];
        StoredScorecard[] shown = [.. scorecards.OrderByDescending(s => s.Scorecard.At).ThenBy(s => s.Scorecard.Id)];
        bool Before(StoredScorecard stored) => assessment is not null && stored.Scorecard.At < assessment.AssessedAt;
        string Name(Guid userId) => names.GetValueOrDefault(userId, string.Empty);

        List<SummaryBlockView> blocks = [];
        foreach (MatchCriterion criterion in criteria.OrderBy(c => c.Type == CriterionType.Required ? 0 : 1))
        {
            ComparisonCellView? cell = rows.TryGetValue(criterion.Id, out MatchRowView? row) ? ComparisonCells.Of(row) : null;
            List<SummaryFindingView> findings = [];
            foreach (StoredScorecard stored in shown)
            {
                ScorecardFinding? finding = stored.Findings.FirstOrDefault(f => f.CriterionId == criterion.Id);
                if (finding is not null)
                {
                    findings.Add(new SummaryFindingView(
                        stored.Scorecard.Id, Name(stored.Scorecard.AuthorUserId), stored.Scorecard.InterviewDate, finding.Finding, stored.Notes.GetValueOrDefault(criterion.Id), Before(stored)));
                }
            }

            bool decisiveFinding = findings.Any(f => f.Finding is InterviewFinding.Met or InterviewFinding.NotMet);
            bool stillOpen = (cell is null || cell.Verdict == MatchVerdict.Uncertain) && !decisiveFinding;
            bool anyMet = cell?.Verdict == MatchVerdict.Met || findings.Any(f => f.Finding == InterviewFinding.Met);
            bool anyNotMet = cell?.Verdict == MatchVerdict.NotMet || findings.Any(f => f.Finding == InterviewFinding.NotMet);
            blocks.Add(new SummaryBlockView(
                criterion.Id,
                criterion.Text,
                criterion.Type,
                cell,
                stillOpen,
                anyMet && anyNotMet,
                [.. questions.Where(q => q.CriterionId == criterion.Id).Select(q => new SummaryQuestionView(q.Id, q.Question, q.ListenFor))],
                findings));
        }

        SummaryInterviewView[] interviews = [.. shown.Select(stored =>
        {
            int Count(InterviewFinding finding) => stored.Findings.Count(f => f.Finding == finding);
            return new SummaryInterviewView(
                stored.Scorecard.Id, Name(stored.Scorecard.AuthorUserId), stored.Scorecard.InterviewDate, stored.Scorecard.At,
                Count(InterviewFinding.Met), Count(InterviewFinding.NotMet), Count(InterviewFinding.StillUnclear), Count(InterviewFinding.NotCovered), Before(stored));
        })];

        SummaryEvidenceState evidence = assessment?.Evidence switch
        {
            null => SummaryEvidenceState.NotAssessed,
            MatchEvidenceState.Present => SummaryEvidenceState.Assessed,
            MatchEvidenceState.CvRemoved => SummaryEvidenceState.CvRemoved,
            MatchEvidenceState.CvReplaced => SummaryEvidenceState.CvReplaced,

            // The reader never composes after the retention end; should a caller try, nothing of the evidence is shown.
            _ => throw new InvalidOperationException("A summary is not composed after the retention end."),
        };
        var glance = new SummaryGlanceView(
            evidence,
            assessment?.EarlierEngineVersion ?? false,
            evidenceShown ? assessment!.Summary : null,
            interviews.Length,
            interviews.Length == 0 ? null : interviews.Max(i => i.InterviewDate));

        return new SummaryContent(
            glance,
            [.. blocks.Where(b => b.StillOpen).Select(b => b.CriterionId)],
            [.. blocks.Where(b => b.FindingsDiffer).Select(b => b.CriterionId)],
            blocks,
            interviews);
    }
}
