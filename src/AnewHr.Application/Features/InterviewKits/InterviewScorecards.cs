using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.InterviewKits.Commands.SubmitScorecard;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using Microsoft.Extensions.Logging;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;
using ValidationExceptionModel = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationExceptionModel;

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
        RequireRules(interviewDate, findings, CandidateDates.Today(clock));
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

    /// <summary>
    /// The scorecard's rules held here too, not only by the command's validator (review round 1 L-5): the interview date
    /// today back to 90 days; a <i>Met</i> or <i>Not met</i> finding with a note of 10–1000 characters; any other note at
    /// most 1000. Refused with the validator's codes and property names, so the screen shows them at their fields.
    /// </summary>
    private static void RequireRules(DateOnly interviewDate, IReadOnlyList<SubmittedFinding> findings, DateOnly today)
    {
        List<ValidationExceptionModel> errors = [];
        if (!InterviewScorecard.IsInterviewDate(interviewDate, today))
        {
            errors.Add(new ValidationExceptionModel { Property = nameof(SubmitScorecardCommand.InterviewDate), Errors = [SubmitScorecardCommandValidator.Date] });
        }

        for (int i = 0; i < findings.Count; i++)
        {
            SubmittedFinding finding = findings[i];
            bool blank = string.IsNullOrWhiteSpace(finding.Note);
            string? code = ScorecardFinding.NeedsNote(finding.Finding) && blank ? SubmitScorecardCommandValidator.NoteRequired
                : !blank && !ScorecardFinding.IsNote(finding.Finding, finding.Note!) ? SubmitScorecardCommandValidator.NoteLength
                : null;
            if (code is not null)
            {
                errors.Add(new ValidationExceptionModel { Property = $"{nameof(SubmitScorecardCommand.Findings)}[{i}].Note", Errors = [code] });
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }

    /// <summary>Ids and the business id only: never a note (AC-9).</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "Interview scorecard {ScorecardId} of application {ApplicationId} (candidate {CandidateBusinessId}), replacing: {Replacing}")]
    private static partial void LogSubmitted(ILogger logger, Guid scorecardId, Guid applicationId, string candidateBusinessId, bool replacing);
}
