using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// The one write path of interview question answers (spec 0018; S1, S2, S3, S7): it alone calls the engine for questions,
/// filters the answer, seals the suggestions' words and stores a run (architecture rule, <c>InterviewKitWritePathTests</c>).
/// In order:
/// <list type="number">
/// <item>the application inside the organization and the person's scope (else not found), its newest match assessment
/// opened through the matrix's reading, and the conditions of Clarify, <i>When questions can be suggested</i> — a refusal
/// calls nothing and records nothing;</item>
/// <item>a claim on the application (an autocommit statement): a second request while one runs is <i>already running</i>;</item>
/// <item>the masked text of the CV the assessment read (Recruiting's published read) — only for the quote check, never
/// sent — and the asker's language;</item>
/// <item>the engine through the gateway, outside any transaction (B-85), with the <i>Uncertain</i> rows only: an unavailable
/// engine stores nothing; leaving the screen cancels the call (recorded <i>Cancelled</i>);</item>
/// <item>every suggestion checked (<see cref="SuggestionFilter"/>), the kept ones' words sealed;</item>
/// <item>one short transaction: the application held <c>FOR SHARE</c>, the conditions checked again, the newest assessment
/// unchanged, the CV it read held <c>FOR KEY SHARE</c> and still current — else <i>changed meanwhile</i>, nothing stored
/// (the call stays on the audit log); then the run, its suggestions and their sealed words are stored.</item>
/// </list>
/// The claim is released at the end, whatever happened. Nothing here changes a stage, the matrix or a verdict (BR-01).
/// </summary>
public sealed partial class SuggestQuestionsFlow(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    MatchAssessmentReading reading,
    IMatchAssessmentRepository assessments,
    IInterviewKitRepository kits,
    IMaskedCvTextReader cvText,
    IAskerLanguage askerLanguage,
    IEngineGateway gateway,
    IKitSuggestionSealer sealer,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<SuggestQuestionsFlow> logger)
{
    /// <summary>A claim older than this counts as free (a crashed request): three attempts of 120 s and a margin, as spec 0016.</summary>
    public static readonly TimeSpan ClaimLifetime = TimeSpan.FromMinutes(8);

    private Guid TenantId => currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    private Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>Asks the engine for questions and answers the new run's id.</summary>
    public async Task<Guid> SuggestAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        MatchSubject subject = await subjects.FindAsync(applicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        DateOnly today = CandidateDates.Today(clock);
        OpenedAssessment? newest = subject.Archived || KitRefusals.RetentionEnded(subject, today) ? null : await reading.OpenNewestAsync(subject, cancellationToken);
        if (KitRefusals.Of(subject, today, newest) is { } refusal)
        {
            throw new ConflictException(KitRefusals.CodeOf(refusal));
        }

        OpenedAssessment assessment = newest!;
        DateTimeOffset claimedAt = clock.GetUtcNow();
        Guid claimId = Guid.CreateVersion7(claimedAt);
        if (!await kits.TryClaimAsync(subject.ApplicationId, claimId, claimedAt, claimedAt - ClaimLifetime, cancellationToken))
        {
            throw new ConflictException(ConflictException.KitRunning);
        }

        try
        {
            IReadOnlyList<OpenedMatchRow> uncertain = UncertainRows.Of(assessment.Rows);
            MaskedCvText text = await ReadTextAsync(subject, assessment.CvId, cancellationToken);
            InterviewQuestionInput input = InterviewQuestionInput.Of(uncertain, await askerLanguage.TagAsync(cancellationToken));
            EngineResult<InterviewQuestionAnswer> result = await gateway.RunAsync(InterviewQuestionTasks.Suggest, input, cancellationToken);
            if (result.Unavailable is { } reason)
            {
                throw new EngineUnavailableException(reason);
            }

            FilteredSuggestions filtered = SuggestionFilter.Apply(
                result.Value!.Suggestions,
                [.. uncertain.Select(r => new FilterCriterion(r.Place, r.CriterionId, r.Criterion.Text, r.Criterion.Note, [.. r.Passages.Select(p => p.Text)]))],
                ExplanationQuoteCheck.Of(text.Pages.Select(p => p.Text)),
                ProtectedWords.Product);
            (InterviewQuestionRun run, IReadOnlyList<InterviewQuestionSuggestion> suggestions, IReadOnlyList<InterviewQuestionSuggestionText> texts) =
                Build(subject, assessment, input, result, filtered);

            // The answer is paid for: once it is in, it is stored even if the person has left meanwhile.
            await unitOfWork.InTransactionAsync(
                async token =>
                {
                    await RecheckAsync(subject, assessment, token);
                    kits.AddRun(run, suggestions, texts);
                    await unitOfWork.SaveChangesAsync(token);
                    return true;
                },
                CancellationToken.None);
            LogSuggested(logger, run.Id, subject.ApplicationId, subject.CandidateBusinessId, suggestions.Count, filtered.SetAsideByRules, filtered.SetAsideProtected);
            return run.Id;
        }
        finally
        {
            await kits.ReleaseAsync(subject.ApplicationId, claimId, CancellationToken.None);
        }
    }

    /// <summary>The masked text of the CV the assessment read; a CV replaced or removed meanwhile is <i>changed meanwhile</i>.</summary>
    private async Task<MaskedCvText> ReadTextAsync(MatchSubject subject, Guid cvId, CancellationToken cancellationToken)
    {
        try
        {
            return await cvText.MaskedPagesAsync(subject.CandidateId, cvId, cancellationToken);
        }
        catch (ConflictException)
        {
            throw new ConflictException(ConflictException.KitChanged);
        }
    }

    private (InterviewQuestionRun, IReadOnlyList<InterviewQuestionSuggestion>, IReadOnlyList<InterviewQuestionSuggestionText>) Build(
        MatchSubject subject, OpenedAssessment assessment, InterviewQuestionInput input, EngineResult<InterviewQuestionAnswer> result, FilteredSuggestions filtered)
    {
        DateTimeOffset now = clock.GetUtcNow();
        Guid tenantId = TenantId;
        var run = InterviewQuestionRun.Create(
            Guid.CreateVersion7(now), tenantId, subject.ApplicationId, assessment.AssessmentId, assessment.CvId, result.Model!, result.EngineVersion!, input.QuestionLanguage.Text,
            filtered.SetAsideByRules, filtered.SetAsideProtected, ActorId, now);
        List<InterviewQuestionSuggestion> suggestions = [];
        List<InterviewQuestionSuggestionText> texts = [];
        foreach (KeptSuggestion kept in filtered.Kept)
        {
            var suggestion = new InterviewQuestionSuggestion(Guid.CreateVersion7(now), tenantId, run.Id, kept.CriterionId, suggestions.Count + 1);
            suggestions.Add(suggestion);
            byte[] plain = KitSuggestionDocument.Serialize(new KitSuggestionWords(kept.Question, kept.ListenFor));
            texts.Add(new InterviewQuestionSuggestionText(suggestion.Id, tenantId, assessment.CvId, sealer.Seal(plain, new KitSuggestionBinding(tenantId, run.Id, suggestion.Id))));
        }

        return (run, suggestions, texts);
    }

    /// <summary>Inside the storing transaction: nothing the answer rests on may have changed during the call.</summary>
    private async Task RecheckAsync(MatchSubject read, OpenedAssessment assessment, CancellationToken cancellationToken)
    {
        if (!await assessments.HoldApplicationAsync(read.ApplicationId, cancellationToken))
        {
            throw new NotFoundException();
        }

        MatchSubject now = await subjects.FindAsync(read.ApplicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        DateOnly today = CandidateDates.Today(clock);
        if (now.Archived || KitRefusals.RetentionEnded(now, today) || now.PositionStatus != Domain.Recruiting.PositionStatus.Open
            || (await assessments.NewestAsync(read.ApplicationId, cancellationToken))?.Id != assessment.AssessmentId
            || await assessments.HoldCurrentCvAsync(read.CandidateId, cancellationToken) != assessment.CvId)
        {
            throw new ConflictException(ConflictException.KitChanged);
        }
    }

    /// <summary>Ids, the business id and counts only: never a question, a listen-for line or CV text (AC-9).</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "Interview questions {RunId} of application {ApplicationId} (candidate {CandidateBusinessId}): {Kept} kept, {SetAsideByRules} set aside by the rules, {SetAsideProtected} set aside as protected")]
    private static partial void LogSuggested(ILogger logger, Guid runId, Guid applicationId, string candidateBusinessId, int kept, int setAsideByRules, int setAsideProtected);
}
