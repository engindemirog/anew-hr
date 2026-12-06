using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>One finding as submitted: the criterion, the finding and the note (none or blank for no note).</summary>
public sealed record SubmittedFinding(Guid CriterionId, InterviewFinding Finding, string? Note)
{
    /// <summary>The note is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(SubmittedFinding)} {{ CriterionId = {CriterionId}, Finding = {Finding} }}";
}

/// <summary>
/// Records a person's own interview scorecard (spec 0018, Requirement 6; BR-01, BR-10): in one short transaction the
/// application is held <c>FOR NO KEY UPDATE</c> (plan amendment A-8) and only then read, must not be archived nor past its retention end, the
/// findings must cover exactly the position's criteria in their order, and the scorecard the person names as the one it
/// replaces must be their shown one (none for a first) — else <i>changed meanwhile</i>. Append-only: a new submission
/// names the one it replaces, which stays stored. Nothing here changes a stage, the matrix or a human verdict.
/// </summary>
public sealed partial class InterviewScorecards(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    IInterviewKitRepository kits,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<InterviewScorecards> logger)
{
    /// <summary>Submits the scorecard and answers the application's id.</summary>
    public async Task<Guid> SubmitAsync(Guid applicationId, DateOnly interviewDate, Guid? replacesId, IReadOnlyList<SubmittedFinding> findings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(findings);
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        Guid authorId = currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        (Guid scorecardId, string businessId) = await unitOfWork.InTransactionAsync(
            async token =>
            {
                // The lock first, then the read: the archive state and retention end are the committed ones (review round 1 L-3).
                if (!await kits.LockApplicationAsync(applicationId, token))
                {
                    throw new NotFoundException();
                }

                MatchSubject subject = await subjects.FindAsync(applicationId, visibility.Scope, token) ?? throw new NotFoundException();

                KitRefusals.RequireOpenRecord(subject, CandidateDates.Today(clock));
                if (!findings.Select(f => f.CriterionId).SequenceEqual(subject.Criteria.Select(c => c.Id)))
                {
                    throw new ConflictException(ConflictException.KitChanged);
                }

                Guid? shown = (await kits.ShownScorecardsAsync(subject.ApplicationId, token)).FirstOrDefault(s => s.Scorecard.AuthorUserId == authorId)?.Scorecard.Id;
                if (shown != replacesId)
                {
                    throw new ConflictException(ConflictException.KitChanged);
                }

                DateTimeOffset now = clock.GetUtcNow();
                var scorecard = new InterviewScorecard(Guid.CreateVersion7(now), tenantId, subject.ApplicationId, authorId, interviewDate, replacesId, now);
                List<ScorecardFinding> rows = [.. findings.Select((f, i) => new ScorecardFinding(scorecard.Id, tenantId, f.CriterionId, i + 1, f.Finding))];
                List<ScorecardNote> notes = [.. findings.Where(f => !string.IsNullOrWhiteSpace(f.Note)).Select(f => new ScorecardNote(scorecard.Id, tenantId, f.CriterionId, f.Note!))];
                kits.AddScorecard(scorecard, rows, notes);
                await unitOfWork.SaveChangesAsync(token);
                return (scorecard.Id, subject.CandidateBusinessId);
            },
            cancellationToken);
        LogSubmitted(logger, scorecardId, applicationId, businessId, replacesId is not null);
        return applicationId;
    }

    /// <summary>Ids and the business id only: never a note (AC-9).</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "Interview scorecard {ScorecardId} of application {ApplicationId} (candidate {CandidateBusinessId}), replacing: {Replacing}")]
    private static partial void LogSubmitted(ILogger logger, Guid scorecardId, Guid applicationId, string candidateBusinessId, bool replacing);
}
