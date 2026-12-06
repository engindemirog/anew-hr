using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;

namespace AnewHr.Application.Features.CandidateSummaries;

/// <summary>
/// Reads a Candidate summary (spec 0019): a pure read of what specs 0016 and 0018 store. The application, its position and
/// stage are found through the row rule (a position not naming the Hiring Manager, another organization's application:
/// "not found", exactly as an unknown id; plan amendment A-3). From the day after the candidate's retention end only the
/// head is answered — no assessment, kit question or scorecard is read. Otherwise the newest assessment is read through spec
/// 0016's own card reading (so a block shows exactly what the card and a comparison cell show; A-1), the kit questions not
/// removed and the shown scorecards through spec 0018's repository reads (a replaced scorecard and an undecided suggestion
/// are never read; A-2), and <see cref="SummaryComposer"/> lays them out. No engine call, nothing written, no audit entry.
/// </summary>
public sealed class CandidateSummaryReading(
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    MatchAssessmentReading matrix,
    IInterviewKitRepository kits,
    IStaffDirectory staff,
    TimeProvider clock)
{
    public async Task<CandidateSummaryView> ReadAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        PositionScope scope = visibility.Scope;
        MatchSubject subject = await subjects.FindAsync(applicationId, scope, cancellationToken) ?? throw new NotFoundException();
        MatchPosition position = await subjects.PositionAsync(subject.PositionId, scope, cancellationToken) ?? throw new NotFoundException();
        MatchColumnSubject column = (await subjects.ColumnsAsync(position, [subject.ApplicationId], scope, cancellationToken))
            .SingleOrDefault(c => c.Subject.ApplicationId == subject.ApplicationId) ?? throw new NotFoundException();
        // One read of the clock: the prepared-at time and the day the retention end is compared with are the same instant.
        DateTimeOffset now = clock.GetUtcNow();
        DateOnly today = DateOnly.FromDateTime(now.UtcDateTime);

        CandidateSummaryView Head(CandidateSummaryState state, SummaryContent? content) => new(
            subject.ApplicationId,
            subject.CandidateBusinessId,
            column.Stage,
            subject.Archived,
            position.Id,
            position.BusinessId,
            position.Title,
            subject.PositionStatus,
            now,
            state,
            content?.Glance,
            content?.StillOpen ?? [],
            content?.FindingsDiffer ?? [],
            content?.Blocks ?? [],
            content?.Interviews ?? []);

        // The retention end day itself is still shown; from the next day nothing of the evidence or the interviews is read.
        if (subject.RetentionEndsOn < today)
        {
            return Head(CandidateSummaryState.RetentionEnded, null);
        }

        MatchAssessmentDetails? assessment = (await matrix.ViewOfAsync(subject, cancellationToken)).Assessment;

        // The card reads its own date a moment later: if the day turned past the retention end in between, it answers
        // RetentionEnded with nothing of the evidence, and so does the summary — the head only, no kit or scorecard read.
        if (assessment is { Evidence: MatchEvidenceState.RetentionEnded })
        {
            return Head(CandidateSummaryState.RetentionEnded, null);
        }

        IReadOnlyList<Domain.CandidateEngine.InterviewKitQuestion> questions = await kits.KitQuestionsAsync(subject.ApplicationId, cancellationToken);
        IReadOnlyList<StoredScorecard> scorecards = await kits.ShownScorecardsAsync(subject.ApplicationId, cancellationToken);
        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync([.. scorecards.Select(s => s.Scorecard.AuthorUserId).Distinct()], cancellationToken);
        return Head(CandidateSummaryState.Shown, SummaryComposer.Compose(position.Criteria, assessment, questions, scorecards, names));
    }
}
