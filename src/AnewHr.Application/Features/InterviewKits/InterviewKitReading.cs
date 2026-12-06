using System.Security.Cryptography;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Identity;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// What HR and the position's Hiring Manager read of an application's interview kit and scorecards (spec 0018,
/// Requirements 5–8): through the row rule (a position not naming the Hiring Manager is not found); the kit questions not
/// removed; for HR only, the undecided suggestions of the newest answer whose words still exist, its stamp and set-aside
/// counts, and whether questions can be asked now; the shown scorecards. After the retention end nothing of it is returned
/// (checked here, on the server). Masked: the business id only. Suggestion words that do not open are an error, never other
/// words; the log names the business id only.
/// </summary>
public sealed partial class InterviewKitReading(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    MatchAssessmentReading matrix,
    IInterviewKitRepository kits,
    IKitSuggestionSealer sealer,
    IStaffDirectory staff,
    TimeProvider clock,
    ILogger<InterviewKitReading> logger)
{
    private bool IsHr => currentUser.Role is Role.HrSpecialist or Role.HrManager;

    private Guid Me => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    public async Task<InterviewKitView> ViewAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        MatchSubject subject = await subjects.FindAsync(applicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        DateOnly today = CandidateDates.Today(clock);
        if (KitRefusals.RetentionEnded(subject, today))
        {
            return new InterviewKitView(
                subject.ApplicationId, subject.CandidateBusinessId, subject.Archived, true, IsHr ? new SuggestState(KitRefusal.RetentionEnded, 0) : null, null, [], 0, [], null);
        }

        OpenedAssessment? newest = await matrix.OpenNewestAsync(subject, cancellationToken);
        IReadOnlyList<InterviewKitQuestion> questions = await kits.KitQuestionsAsync(subject.ApplicationId, cancellationToken);
        IReadOnlyList<StoredScorecard> scorecards = await kits.ShownScorecardsAsync(subject.ApplicationId, cancellationToken);
        InterviewQuestionRun? run = IsHr ? await kits.NewestRunAsync(subject.ApplicationId, cancellationToken) : null;
        IReadOnlyList<StoredKitSuggestion> suggestions = run is null ? [] : await kits.SuggestionsAsync(run.Id, cancellationToken);
        Dictionary<Guid, KitSuggestionWords> undecided = suggestions.Where(s => !s.Decided && s.Sealed is not null)
            .ToDictionary(s => s.Suggestion.Id, s => Open(subject, run!, s.Suggestion, s.Sealed!));
        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync(
            [.. questions.Select(q => q.AddedByUserId).Concat(scorecards.Select(s => s.Scorecard.AuthorUserId)).Concat(run is null ? [] : [run.RequestedByUserId]).Distinct()],
            cancellationToken);

        Dictionary<Guid, MatchVerdict> verdicts = newest is null ? [] : newest.Rows.ToDictionary(r => r.CriterionId, r => r.VerdictAsSeen);
        List<KitCriterionView> criteria = [];
        for (int i = 0; i < subject.Criteria.Count; i++)
        {
            MatchCriterion criterion = subject.Criteria[i];
            criteria.Add(new KitCriterionView(
                criterion.Id,
                i + 1,
                criterion.Text,
                criterion.Type,
                verdicts.TryGetValue(criterion.Id, out MatchVerdict verdict) ? verdict : null,
                [.. questions.Where(q => q.CriterionId == criterion.Id).Select(q => new KitQuestionView(q.Id, q.Question, q.ListenFor, q.Origin, names.GetValueOrDefault(q.AddedByUserId, string.Empty), q.AddedAt))],
                [.. suggestions.Where(s => s.Suggestion.CriterionId == criterion.Id && undecided.ContainsKey(s.Suggestion.Id))
                    .Select(s => new KitSuggestionView(s.Suggestion.Id, undecided[s.Suggestion.Id].Question, undecided[s.Suggestion.Id].ListenFor))]));
        }

        SuggestState? suggest = IsHr ? await SuggestStateAsync(subject, today, newest, cancellationToken) : null;
        KitRunView? runView = run is null ? null : new KitRunView(
            run.Id, run.Model, run.RequestedAt, names.GetValueOrDefault(run.RequestedByUserId, string.Empty), suggestions.Count, run.SetAsideByRules, run.SetAsideProtected,
            undecided.Count, newest is not null && newest.AssessmentId != run.AssessmentId);
        Guid me = Me;
        return new InterviewKitView(
            subject.ApplicationId,
            subject.CandidateBusinessId,
            subject.Archived,
            false,
            suggest,
            runView,
            criteria,
            questions.Count,
            [.. scorecards.Select(s => Summary(s, names, me))],
            scorecards.FirstOrDefault(s => s.Scorecard.AuthorUserId == me)?.Scorecard.Id);
    }

    /// <summary>A shown scorecard, read-only; not found outside the person's scope or once replaced (B-123); nothing after the retention end.</summary>
    public async Task<ScorecardView> ScorecardAsync(Guid scorecardId, CancellationToken cancellationToken)
    {
        StoredScorecard stored = await kits.FindShownScorecardAsync(scorecardId, cancellationToken) ?? throw new NotFoundException();
        MatchSubject subject = await subjects.FindAsync(stored.Scorecard.ApplicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        if (KitRefusals.RetentionEnded(subject, CandidateDates.Today(clock)))
        {
            throw new ConflictException(ConflictException.KitRetentionEnded);
        }

        IReadOnlyDictionary<Guid, MatchCriterion> criteria = await subjects.CriteriaAsync([.. stored.Findings.Select(f => f.CriterionId)], cancellationToken);
        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync([stored.Scorecard.AuthorUserId], cancellationToken);
        return new ScorecardView(
            stored.Scorecard.Id,
            subject.ApplicationId,
            subject.CandidateBusinessId,
            names.GetValueOrDefault(stored.Scorecard.AuthorUserId, string.Empty),
            stored.Scorecard.AuthorUserId == Me,
            stored.Scorecard.InterviewDate,
            stored.Scorecard.At,
            [.. stored.Findings.OrderBy(f => f.Place).Select(f => new ScorecardBlockView(
                f.CriterionId, f.Place, criteria[f.CriterionId].Text, criteria[f.CriterionId].Type, f.Finding, stored.Notes.GetValueOrDefault(f.CriterionId)))]);
    }

    /// <summary>
    /// The first failing condition, else a request running for the application (another session's live claim, as the
    /// request itself sees it: younger than the claim lifetime). The request still refuses with <c>kit.running</c>; the view
    /// only tells the button before it is pressed (VERIFY round 1 F-2).
    /// </summary>
    private async Task<SuggestState> SuggestStateAsync(MatchSubject subject, DateOnly today, OpenedAssessment? newest, CancellationToken cancellationToken)
    {
        int uncertain = newest is { Evidence: MatchEvidenceState.Present } ? UncertainRows.Of(newest.Rows).Count : 0;
        KitRefusal? refusal = KitRefusals.Of(subject, today, newest);
        if (refusal is null && await kits.IsClaimedAsync(subject.ApplicationId, clock.GetUtcNow() - SuggestQuestionsFlow.ClaimLifetime, cancellationToken))
        {
            refusal = KitRefusal.Running;
        }

        return new SuggestState(refusal, uncertain);
    }

    private static ScorecardSummaryView Summary(StoredScorecard stored, IReadOnlyDictionary<Guid, string> names, Guid me)
    {
        int Count(InterviewFinding finding) => stored.Findings.Count(f => f.Finding == finding);
        return new ScorecardSummaryView(
            stored.Scorecard.Id, names.GetValueOrDefault(stored.Scorecard.AuthorUserId, string.Empty), stored.Scorecard.AuthorUserId == me, stored.Scorecard.InterviewDate, stored.Scorecard.At,
            Count(InterviewFinding.Met), Count(InterviewFinding.NotMet), Count(InterviewFinding.StillUnclear), Count(InterviewFinding.NotCovered));
    }

    private KitSuggestionWords Open(MatchSubject subject, InterviewQuestionRun run, InterviewQuestionSuggestion suggestion, byte[] sealedWords)
    {
        try
        {
            return KitSuggestionDocument.Deserialize(sealer.Open(sealedWords, new KitSuggestionBinding(suggestion.TenantId, run.Id, suggestion.Id)));
        }
        catch (Exception exception) when (exception is CryptographicException or KitSuggestionUnreadableException)
        {
            LogUnreadable(logger, run.Id, subject.CandidateBusinessId);
            throw new KitSuggestionUnreadableException();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A stored suggestion of interview question run {RunId} (candidate {CandidateBusinessId}) does not open")]
    private static partial void LogUnreadable(ILogger logger, Guid runId, string candidateBusinessId);
}
