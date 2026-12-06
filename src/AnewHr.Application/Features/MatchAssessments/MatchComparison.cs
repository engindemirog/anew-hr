using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// Reads a side-by-side comparison (spec 0017): a pure read of spec 0016's assessments. The position and every named
/// application are found through the row rule (a position not naming the Hiring Manager, another position's or another
/// organization's application: "not found", never a partial grid) before any assessment is read. Each column is read by
/// spec 0016's own <see cref="MatchAssessmentReading"/>, so a cell shows exactly what the card shows; after the candidate's
/// retention end a column reads nothing of the assessment. No engine call, nothing written, no audit entry; columns are
/// in the order the applications were added, ties by business id — never by verdicts (BR-01).
/// </summary>
public sealed class MatchComparison(PositionVisibility visibility, IMatchSubjectReader subjects, MatchAssessmentReading reading, TimeProvider clock)
{
    public async Task<ComparisonView> CompareAsync(Guid positionId, IReadOnlyList<Guid> applicationIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(applicationIds);
        PositionScope scope = visibility.Scope;
        MatchPosition position = await subjects.PositionAsync(positionId, scope, cancellationToken) ?? throw new NotFoundException();
        IReadOnlyList<MatchColumnSubject> found = await subjects.ColumnsAsync(position.Id, applicationIds, scope, cancellationToken);
        HashSet<Guid> named = [.. applicationIds];
        if (found.Count != named.Count || found.Any(c => !named.Contains(c.Subject.ApplicationId) || c.Subject.PositionId != position.Id))
        {
            throw new NotFoundException();
        }

        // Every Must-have before every Nice-to-have, each group in the position's own order (OrderBy is stable).
        ComparisonCriterionView[] rows = [.. position.Criteria
            .OrderBy(c => c.Type == CriterionType.Required ? 0 : 1)
            .Select(c => new ComparisonCriterionView(c.Id, c.Text, c.Type))];
        DateOnly today = CandidateDates.Today(clock);
        List<ComparisonColumnView> columns = [];
        foreach (MatchColumnSubject column in found.OrderBy(c => c.AppliedAt).ThenBy(c => c.Subject.CandidateBusinessId, StringComparer.Ordinal))
        {
            columns.Add(await ColumnAsync(column, rows, today, cancellationToken));
        }

        return new ComparisonView(position.Id, position.BusinessId, position.Title, rows, columns);
    }

    private async Task<ComparisonColumnView> ColumnAsync(MatchColumnSubject column, IReadOnlyList<ComparisonCriterionView> rows, DateOnly today, CancellationToken cancellationToken)
    {
        MatchSubject subject = column.Subject;
        ComparisonColumnView Shown(ComparisonColumnState state, bool earlier = false, MatchSummaryView? summary = null, IReadOnlyList<ComparisonCellView>? cells = null) =>
            new(subject.ApplicationId, subject.CandidateBusinessId, column.Stage, subject.Archived, state, earlier, summary, cells ?? []);

        if (subject.RetentionEndsOn < today)
        {
            return Shown(ComparisonColumnState.RetentionEnded);
        }

        MatchAssessmentDetails? details = (await reading.ViewOfAsync(subject, cancellationToken)).Assessment;
        if (details is null)
        {
            return Shown(ComparisonColumnState.NotAssessed);
        }

        return details.Evidence switch
        {
            MatchEvidenceState.Present => Shown(
                ComparisonColumnState.Assessed,
                details.EarlierEngineVersion,
                details.Summary,
                [.. rows.Select(r => details.Rows.FirstOrDefault(d => d.CriterionId == r.Id)).OfType<MatchRowView>().Select(ComparisonCells.Of)]),
            MatchEvidenceState.CvReplaced => Shown(ComparisonColumnState.CvReplaced, details.EarlierEngineVersion),
            MatchEvidenceState.CvRemoved => Shown(ComparisonColumnState.CvRemoved, details.EarlierEngineVersion),
            _ => Shown(ComparisonColumnState.RetentionEnded),
        };
    }
}
