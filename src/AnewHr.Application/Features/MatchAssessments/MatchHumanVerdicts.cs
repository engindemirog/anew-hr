using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// Records a person's own verdict on one row (spec 0016, Requirement 7; BR-10, BR-01): in one short transaction the
/// application's row is held <c>FOR SHARE</c>, the assessment must be the application's newest and its row's evidence
/// still stored (held <c>FOR SHARE</c>, so a CV replace waits for it) — else <i>changed meanwhile</i>; after the
/// retention end nothing is recorded. The verdict and its note are appended; the engine's row is never touched, and
/// nothing here changes a stage or archives.
/// </summary>
public sealed partial class MatchHumanVerdicts(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    IMatchAssessmentRepository assessments,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<MatchHumanVerdicts> logger)
{
    /// <summary>Records the verdict and answers the application's id.</summary>
    public async Task<Guid> RecordAsync(Guid assessmentId, Guid criterionId, MatchVerdict verdict, string note, CancellationToken cancellationToken)
    {
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        Guid actorId = currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        MatchAssessment assessment = await assessments.FindAsync(assessmentId, cancellationToken) ?? throw new NotFoundException();
        if (assessment.Rows.All(r => r.CriterionId != criterionId))
        {
            throw new NotFoundException();
        }

        string businessId = await unitOfWork.InTransactionAsync(
            async token =>
            {
                MatchSubject subject = await subjects.FindAsync(assessment.ApplicationId, visibility.Scope, token) ?? throw new NotFoundException();
                if (!await assessments.HoldApplicationAsync(subject.ApplicationId, token))
                {
                    throw new NotFoundException();
                }

                if (subject.RetentionEndsOn < CandidateDates.Today(clock))
                {
                    throw new ConflictException(ConflictException.MatchRetentionEnded);
                }

                if ((await assessments.NewestAsync(subject.ApplicationId, token))?.Id != assessment.Id
                    || !await assessments.HoldEvidenceAsync(assessment.Id, criterionId, token))
                {
                    throw new ConflictException(ConflictException.MatchChanged);
                }

                DateTimeOffset now = clock.GetUtcNow();
                var recorded = new HumanVerdict(Guid.CreateVersion7(now), tenantId, assessment.Id, criterionId, verdict, actorId, now);
                assessments.AddHumanVerdict(recorded, new HumanVerdictNote(recorded.Id, tenantId, note));
                await unitOfWork.SaveChangesAsync(token);
                return subject.CandidateBusinessId;
            },
            cancellationToken);
        LogRecorded(logger, assessment.Id, criterionId, businessId, verdict);
        return assessment.ApplicationId;
    }

    /// <summary>Ids, the business id and the verdict only: never the note (AC-9).</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "Human verdict on match assessment {AssessmentId}, criterion {CriterionId} (candidate {CandidateBusinessId}): {Verdict}")]
    private static partial void LogRecorded(ILogger logger, Guid assessmentId, Guid criterionId, string candidateBusinessId, MatchVerdict verdict);
}
