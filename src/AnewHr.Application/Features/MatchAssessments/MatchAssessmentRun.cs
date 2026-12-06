using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// The one write path of match assessments (spec 0016; S1, S2, S7): it alone calls the engine for the matrix, checks the
/// answer's passages, seals the evidence and stores an assessment (architecture rule, <c>MatchAssessmentRulesTests</c>).
/// In order:
/// <list type="number">
/// <item>the application inside the organization and the person's scope (else not found), and the conditions of Clarify,
/// <i>When it can run</i> — a refusal calls nothing and records nothing;</item>
/// <item>a claim on the application (an autocommit statement), so a second request while one runs is refused as
/// <i>already running</i> without a call; two applications run independently;</item>
/// <item>the masked evidence text of the current CV (Recruiting's published read) and the asker's language;</item>
/// <item>the engine through the gateway, outside any transaction (B-85): an unavailable engine stores nothing, leaving the
/// screen cancels the call (recorded <i>Cancelled</i>);</item>
/// <item>every passage checked against the masked text (<see cref="PassageMatcher"/>), each row's words sealed;</item>
/// <item>one short transaction: the application's row held <c>FOR SHARE</c>, the conditions checked again, the CV row held
/// <c>FOR KEY SHARE</c> and compared with the CV read, the criteria compared with those read — any change answers
/// <i>changed meanwhile</i> and stores nothing (the call stays on the audit log); then the assessment, its rows and its
/// evidence are stored.</item>
/// </list>
/// The claim is released at the end, whatever happened. Nothing here changes a stage or archives (BR-01).
/// </summary>
public sealed partial class MatchAssessmentRun(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    IMatchAssessmentRepository assessments,
    IMaskedCvTextReader cvText,
    IAskerLanguage askerLanguage,
    IEngineGateway gateway,
    IMatchEvidenceSealer sealer,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<MatchAssessmentRun> logger)
{
    /// <summary>A claim older than this counts as free (a crashed run): three attempts of 120 s and a margin (plan 0016, Risks).</summary>
    public static readonly TimeSpan ClaimLifetime = TimeSpan.FromMinutes(8);

    private Guid TenantId => currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    private Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>Assesses the application and answers the new assessment's id.</summary>
    public async Task<Guid> AssessAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        MatchSubject subject = await subjects.FindAsync(applicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        if (MatchRefusals.Of(subject, CandidateDates.Today(clock)) is { } refusal)
        {
            throw new ConflictException(MatchRefusals.CodeOf(refusal));
        }

        DateTimeOffset claimedAt = clock.GetUtcNow();
        Guid claimId = Guid.CreateVersion7(claimedAt);
        if (!await assessments.TryClaimAsync(subject.ApplicationId, claimId, claimedAt, claimedAt - ClaimLifetime, cancellationToken))
        {
            throw new ConflictException(ConflictException.MatchRunning);
        }

        try
        {
            MaskedCvText text = await ReadTextAsync(subject, cancellationToken);
            MatchAssessmentInput input = MatchAssessmentInput.Of(text, subject.Criteria, await askerLanguage.TagAsync(cancellationToken));
            EngineResult<MatchAssessmentAnswer> result = await gateway.RunAsync(MatchAssessmentTasks.Assess, input, cancellationToken);
            if (result.Unavailable is { } reason)
            {
                throw new EngineUnavailableException(reason);
            }

            (MatchAssessment assessment, IReadOnlyList<MatchAssessmentEvidence> evidence) = Build(subject, text, input, result);

            // The answer is paid for: once it is in, it is stored even if the person has left meanwhile.
            await unitOfWork.InTransactionAsync(
                async token =>
                {
                    await RecheckAsync(subject, text.CvId, token);
                    assessments.Add(assessment, evidence);
                    await unitOfWork.SaveChangesAsync(token);
                    return true;
                },
                CancellationToken.None);
            LogAssessed(logger, assessment.Id, subject.ApplicationId, subject.CandidateBusinessId, assessment.Rows.Count, assessment.Rows.Sum(r => r.PassagesDropped));
            return assessment.Id;
        }
        finally
        {
            await assessments.ReleaseAsync(subject.ApplicationId, claimId, CancellationToken.None);
        }
    }

    /// <summary>The masked text of the CV the conditions saw; a CV replaced or removed meanwhile is <i>changed meanwhile</i>.</summary>
    private async Task<MaskedCvText> ReadTextAsync(MatchSubject subject, CancellationToken cancellationToken)
    {
        try
        {
            return await cvText.MaskedPagesAsync(subject.CandidateId, subject.Cv!.Id, cancellationToken);
        }
        catch (ConflictException)
        {
            throw new ConflictException(ConflictException.MatchChanged);
        }
    }

    private (MatchAssessment Assessment, IReadOnlyList<MatchAssessmentEvidence> Evidence) Build(
        MatchSubject subject, MaskedCvText text, MatchAssessmentInput input, EngineResult<MatchAssessmentAnswer> result)
    {
        DateTimeOffset now = clock.GetUtcNow();
        Guid tenantId = TenantId;
        var assessment = MatchAssessment.Create(
            Guid.CreateVersion7(now), tenantId, subject.ApplicationId, text.CvId, subject.CriteriaRevision, result.Model!, result.EngineVersion!, input.ExplanationLanguage.Text, ActorId, now);
        PassageIndex pages = PassageMatcher.Index(text.Pages.Select(p => new CvSection(p.Number, p.Text))); // once per answer (L-3)
        List<MatchAssessmentEvidence> evidence = [];
        for (int i = 0; i < subject.Criteria.Count; i++)
        {
            MatchCriterion criterion = subject.Criteria[i];
            MatchAnswerRow row = result.Value!.RowOf(i + 1);
            PassageCheck check = PassageMatcher.Check(row.Passages, pages, text.PagesNumbered);
            assessment.AddRow(criterion.Id, row.Verdict, check.Accepted.Count, check.Dropped);
            byte[] plain = MatchEvidenceDocument.Serialize(new MatchEvidence(row.Explanation, check.Accepted));
            evidence.Add(new MatchAssessmentEvidence(assessment.Id, tenantId, criterion.Id, text.CvId, sealer.Seal(plain, new MatchEvidenceBinding(tenantId, assessment.Id, criterion.Id))));
        }

        return (assessment, evidence);
    }

    /// <summary>Inside the storing transaction: nothing the assessment rests on may have changed during the call.</summary>
    private async Task RecheckAsync(MatchSubject read, Guid cvId, CancellationToken cancellationToken)
    {
        if (!await assessments.HoldApplicationAsync(read.ApplicationId, cancellationToken))
        {
            throw new NotFoundException();
        }

        MatchSubject now = await subjects.FindAsync(read.ApplicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        if (MatchRefusals.Of(now, CandidateDates.Today(clock)) is not null
            || now.CriteriaRevision != read.CriteriaRevision
            || !now.Criteria.Select(c => c.Id).SequenceEqual(read.Criteria.Select(c => c.Id))
            || await assessments.HoldCurrentCvAsync(read.CandidateId, cancellationToken) != cvId)
        {
            throw new ConflictException(ConflictException.MatchChanged);
        }
    }

    /// <summary>Ids, the business id and counts only: never a passage, an explanation or CV text (AC-9).</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "Match assessment {AssessmentId} of application {ApplicationId} (candidate {CandidateBusinessId}): {Rows} rows, {Dropped} passages dropped")]
    private static partial void LogAssessed(ILogger logger, Guid assessmentId, Guid applicationId, string candidateBusinessId, int rows, int dropped);
}
