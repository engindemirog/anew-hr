using System.Security.Cryptography;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// HR's decisions on suggestions and changes to the kit (spec 0018, Requirement 5; BR-01, BR-10). Every change runs in one
/// short transaction that holds the application <c>FOR NO KEY UPDATE</c> (plan amendment A-8), so the kit's 40-question
/// limit and "one decision per suggestion" are checked under one lock; an archived application or a passed retention end
/// records nothing. A suggestion is decided only while it belongs to the newest answer (else <i>replaced</i>), is undecided
/// (else <i>already decided</i>) and its words still exist (held <c>FOR SHARE</c>; else <i>changed meanwhile</i>). The
/// engine's stored suggestion never changes; an accepted question is never edited, only removed. Nothing here changes a
/// stage, the matrix or a verdict.
/// </summary>
public sealed partial class InterviewKitEditing(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IMatchSubjectReader subjects,
    IInterviewKitRepository kits,
    IKitSuggestionSealer sealer,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<InterviewKitEditing> logger)
{
    private Guid TenantId => currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    private Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>Accepts a suggestion — as it is, or with the person's question and listen-for line — and answers the application's id.</summary>
    public Task<Guid> AcceptAsync(Guid suggestionId, string? question, string? listenFor, CancellationToken cancellationToken) =>
        DecideAsync(suggestionId, accept: true, question, listenFor, cancellationToken);

    /// <summary>Dismisses a suggestion and answers the application's id.</summary>
    public Task<Guid> DismissAsync(Guid suggestionId, CancellationToken cancellationToken) =>
        DecideAsync(suggestionId, accept: false, null, null, cancellationToken);

    /// <summary>Adds the person's own question to a criterion of the position and answers the application's id.</summary>
    public async Task<Guid> AddAsync(Guid applicationId, Guid criterionId, string question, string? listenFor, CancellationToken cancellationToken)
    {
        await InKitTransactionAsync(applicationId, async (subject, token) =>
        {
            if (subject.Criteria.All(c => c.Id != criterionId))
            {
                throw new NotFoundException();
            }

            await RequireRoomAsync(subject.ApplicationId, token);
            DateTimeOffset now = clock.GetUtcNow();
            var added = new InterviewKitQuestion(
                Guid.CreateVersion7(now), TenantId, subject.ApplicationId, criterionId, KitQuestionOrigin.Human, null, question, string.IsNullOrWhiteSpace(listenFor) ? null : listenFor, ActorId, now);
            kits.AddKitQuestion(added);
            LogChanged(logger, "added", added.Id, subject.ApplicationId, subject.CandidateBusinessId);
        }, cancellationToken);
        return applicationId;
    }

    /// <summary>Removes a kit question (kept on record, no longer shown) and answers the application's id.</summary>
    public async Task<Guid> RemoveAsync(Guid questionId, CancellationToken cancellationToken)
    {
        InterviewKitQuestion question = await kits.FindKitQuestionAsync(questionId, cancellationToken) ?? throw new NotFoundException();
        await InKitTransactionAsync(question.ApplicationId, async (subject, token) =>
        {
            if (await kits.IsRemovedAsync(question.Id, token))
            {
                throw new ConflictException(ConflictException.KitChanged);
            }

            kits.AddRemoval(new InterviewKitQuestionRemoval(question.Id, TenantId, ActorId, clock.GetUtcNow()));
            LogChanged(logger, "removed", question.Id, subject.ApplicationId, subject.CandidateBusinessId);
        }, cancellationToken);
        return question.ApplicationId;
    }

    private async Task<Guid> DecideAsync(Guid suggestionId, bool accept, string? question, string? listenFor, CancellationToken cancellationToken)
    {
        (InterviewQuestionSuggestion suggestion, InterviewQuestionRun run) = await kits.FindSuggestionAsync(suggestionId, cancellationToken) ?? throw new NotFoundException();
        await InKitTransactionAsync(run.ApplicationId, async (subject, token) =>
        {
            if ((await kits.NewestRunAsync(subject.ApplicationId, token))?.Id != run.Id)
            {
                throw new ConflictException(ConflictException.KitReplaced);
            }

            if (await kits.IsDecidedAsync(suggestion.Id, token))
            {
                throw new ConflictException(ConflictException.KitDecided);
            }

            byte[] sealedWords = await kits.HoldSuggestionTextAsync(suggestion.Id, token) ?? throw new ConflictException(ConflictException.KitChanged);
            DateTimeOffset now = clock.GetUtcNow();
            if (!accept)
            {
                kits.AddDecision(new InterviewQuestionDecision(suggestion.Id, TenantId, InterviewQuestionDecisionKind.Dismissed, null, ActorId, now), null);
                LogDecided(logger, suggestion.Id, subject.ApplicationId, subject.CandidateBusinessId, InterviewQuestionDecisionKind.Dismissed);
                return;
            }

            await RequireRoomAsync(subject.ApplicationId, token);
            KitSuggestionWords words = Open(run, suggestion, sealedWords);
            string adoptedQuestion = question?.Trim() ?? words.Question;
            string adoptedListenFor = listenFor?.Trim() ?? words.ListenFor;
            bool changed = !string.Equals(adoptedQuestion, words.Question, StringComparison.Ordinal) || !string.Equals(adoptedListenFor, words.ListenFor, StringComparison.Ordinal);
            var adopted = new InterviewKitQuestion(
                Guid.CreateVersion7(now), TenantId, subject.ApplicationId, suggestion.CriterionId, changed ? KitQuestionOrigin.EngineEdited : KitQuestionOrigin.EngineAccepted,
                suggestion.Id, adoptedQuestion, adoptedListenFor, ActorId, now);
            InterviewQuestionDecisionKind kind = changed ? InterviewQuestionDecisionKind.AcceptedWithChanges : InterviewQuestionDecisionKind.Accepted;
            kits.AddDecision(new InterviewQuestionDecision(suggestion.Id, TenantId, kind, adopted.Id, ActorId, now), adopted);
            LogDecided(logger, suggestion.Id, subject.ApplicationId, subject.CandidateBusinessId, kind);
        }, cancellationToken);
        return run.ApplicationId;
    }

    /// <summary>
    /// One short transaction: the application held first, then read in scope — so its archive state and retention end are
    /// the ones committed before the lock was granted (review round 1 L-3) — not archived, retention not ended; then the
    /// change, saved.
    /// </summary>
    private Task InKitTransactionAsync(Guid applicationId, Func<MatchSubject, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(
            async token =>
            {
                if (!await kits.LockApplicationAsync(applicationId, token))
                {
                    throw new NotFoundException();
                }

                MatchSubject subject = await subjects.FindAsync(applicationId, visibility.Scope, token) ?? throw new NotFoundException();

                KitRefusals.RequireOpenRecord(subject, CandidateDates.Today(clock));
                await change(subject, token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);

    private async Task RequireRoomAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        if ((await kits.KitQuestionsAsync(applicationId, cancellationToken)).Count >= InterviewKitQuestion.MaxPerApplication)
        {
            throw new ConflictException(ConflictException.KitFull);
        }
    }

    private KitSuggestionWords Open(InterviewQuestionRun run, InterviewQuestionSuggestion suggestion, byte[] sealedWords)
    {
        try
        {
            return KitSuggestionDocument.Deserialize(sealer.Open(sealedWords, new KitSuggestionBinding(suggestion.TenantId, run.Id, suggestion.Id)));
        }
        catch (CryptographicException)
        {
            throw new KitSuggestionUnreadableException();
        }
    }

    /// <summary>Ids, the business id and the kind only: never a question or listen-for line (AC-9).</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "Interview suggestion {SuggestionId} of application {ApplicationId} (candidate {CandidateBusinessId}): {Kind}")]
    private static partial void LogDecided(ILogger logger, Guid suggestionId, Guid applicationId, string candidateBusinessId, InterviewQuestionDecisionKind kind);

    [LoggerMessage(Level = LogLevel.Information, Message = "Interview kit question {Change}: {QuestionId} of application {ApplicationId} (candidate {CandidateBusinessId})")]
    private static partial void LogChanged(ILogger logger, string change, Guid questionId, Guid applicationId, string candidateBusinessId);
}
