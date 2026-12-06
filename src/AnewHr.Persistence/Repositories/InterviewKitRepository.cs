using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Spec 0018's tables, inside the tenant filter (A7). Every raw statement writes the tenant explicitly and runs uncomposed
/// (Known traps). The append-only tables are only read and added to; rows are held only on ordinary tables (applications,
/// interview_question_suggestion_texts) — a lock needs the UPDATE right (Known traps).
/// </summary>
internal sealed class InterviewKitRepository(AnewHrDbContext context) : IInterviewKitRepository
{
    public async Task<bool> TryClaimAsync(Guid applicationId, Guid claimId, DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken)
    {
        DateTimeOffset at = now.ToUniversalTime();
        DateTimeOffset stale = staleBefore.ToUniversalTime();
        List<Guid> claimed = await context.Database.SqlQuery<Guid>(
            $"""
            INSERT INTO interview_question_claims (tenant_id, application_id, claim_id, started_at)
            VALUES ({context.CurrentTenantId}, {applicationId}, {claimId}, {at})
            ON CONFLICT (tenant_id, application_id) DO UPDATE SET claim_id = EXCLUDED.claim_id, started_at = EXCLUDED.started_at
            WHERE interview_question_claims.started_at < {stale}
            RETURNING claim_id AS "Value"
            """).ToListAsync(cancellationToken);
        return claimed.Count == 1;
    }

    public Task ReleaseAsync(Guid applicationId, Guid claimId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM interview_question_claims WHERE tenant_id = {context.CurrentTenantId} AND application_id = {applicationId} AND claim_id = {claimId}", cancellationToken);

    public async Task<bool> IsClaimedAsync(Guid applicationId, DateTimeOffset staleBefore, CancellationToken cancellationToken)
    {
        DateTimeOffset stale = staleBefore.ToUniversalTime();
        List<Guid> held = await context.Database.SqlQuery<Guid>(
            $"""
            SELECT claim_id AS "Value" FROM interview_question_claims
            WHERE tenant_id = {context.CurrentTenantId} AND application_id = {applicationId} AND started_at >= {stale}
            """).ToListAsync(cancellationToken);
        return held.Count > 0;
    }

    public async Task<bool> LockApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        List<Guid> held = await context.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM applications WHERE id = {applicationId} AND tenant_id = {context.CurrentTenantId} FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);
        return held.Count == 1;
    }

    public void AddRun(InterviewQuestionRun run, IReadOnlyList<InterviewQuestionSuggestion> suggestions, IReadOnlyList<InterviewQuestionSuggestionText> texts)
    {
        context.InterviewQuestionRuns.Add(run);
        context.InterviewQuestionSuggestions.AddRange(suggestions);
        context.InterviewQuestionSuggestionTexts.AddRange(texts);
    }

    public Task<InterviewQuestionRun?> NewestRunAsync(Guid applicationId, CancellationToken cancellationToken) =>
        context.InterviewQuestionRuns.AsNoTracking().Where(r => r.ApplicationId == applicationId).OrderByDescending(r => r.Sequence).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<StoredKitSuggestion>> SuggestionsAsync(Guid runId, CancellationToken cancellationToken)
    {
        var rows = await (from suggestion in context.InterviewQuestionSuggestions.AsNoTracking()
                          where suggestion.RunId == runId
                          join text in context.InterviewQuestionSuggestionTexts.AsNoTracking() on suggestion.Id equals text.SuggestionId into texts
                          from text in texts.DefaultIfEmpty()
                          orderby suggestion.Place
                          select new
                          {
                              Suggestion = suggestion,
                              Sealed = text == null ? null : text.Sealed,
                              Decided = context.InterviewQuestionDecisions.Any(d => d.SuggestionId == suggestion.Id),
                          })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new StoredKitSuggestion(r.Suggestion, r.Sealed, r.Decided))];
    }

    public async Task<(InterviewQuestionSuggestion Suggestion, InterviewQuestionRun Run)?> FindSuggestionAsync(Guid suggestionId, CancellationToken cancellationToken)
    {
        var found = await (from suggestion in context.InterviewQuestionSuggestions.AsNoTracking()
                           join run in context.InterviewQuestionRuns.AsNoTracking() on suggestion.RunId equals run.Id
                           where suggestion.Id == suggestionId
                           select new { suggestion, run })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : (found.suggestion, found.run);
    }

    public Task<bool> IsDecidedAsync(Guid suggestionId, CancellationToken cancellationToken) =>
        context.InterviewQuestionDecisions.AnyAsync(d => d.SuggestionId == suggestionId, cancellationToken);

    public async Task<byte[]?> HoldSuggestionTextAsync(Guid suggestionId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        List<byte[]> held = await context.Database
            .SqlQuery<byte[]>(
                $"SELECT sealed AS \"Value\" FROM interview_question_suggestion_texts WHERE tenant_id = {context.CurrentTenantId} AND suggestion_id = {suggestionId} FOR SHARE")
            .ToListAsync(cancellationToken);
        return held.Count == 0 ? null : held[0];
    }

    public void AddDecision(InterviewQuestionDecision decision, InterviewKitQuestion? question)
    {
        if (question is not null)
        {
            context.InterviewKitQuestions.Add(question);
        }

        context.InterviewQuestionDecisions.Add(decision);
    }

    public void AddKitQuestion(InterviewKitQuestion question) => context.InterviewKitQuestions.Add(question);

    public async Task<IReadOnlyList<InterviewKitQuestion>> KitQuestionsAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await context.InterviewKitQuestions.AsNoTracking()
            .Where(q => q.ApplicationId == applicationId && !context.InterviewKitQuestionRemovals.Any(r => r.QuestionId == q.Id))
            .OrderBy(q => q.Sequence)
            .ToListAsync(cancellationToken);

    public Task<InterviewKitQuestion?> FindKitQuestionAsync(Guid questionId, CancellationToken cancellationToken) =>
        context.InterviewKitQuestions.AsNoTracking().SingleOrDefaultAsync(q => q.Id == questionId, cancellationToken);

    public Task<bool> IsRemovedAsync(Guid questionId, CancellationToken cancellationToken) =>
        context.InterviewKitQuestionRemovals.AnyAsync(r => r.QuestionId == questionId, cancellationToken);

    public void AddRemoval(InterviewKitQuestionRemoval removal) => context.InterviewKitQuestionRemovals.Add(removal);

    public async Task<IReadOnlyList<StoredScorecard>> ShownScorecardsAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        List<InterviewScorecard> shown = await context.InterviewScorecards.AsNoTracking()
            .Where(s => s.ApplicationId == applicationId && !context.InterviewScorecards.Any(o => o.ReplacesId == s.Id))
            .OrderByDescending(s => s.Sequence)
            .ToListAsync(cancellationToken);
        return await WithFindingsAsync(shown, cancellationToken);
    }

    public async Task<StoredScorecard?> FindShownScorecardAsync(Guid scorecardId, CancellationToken cancellationToken)
    {
        InterviewScorecard? scorecard = await context.InterviewScorecards.AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == scorecardId && !context.InterviewScorecards.Any(o => o.ReplacesId == s.Id), cancellationToken);
        return scorecard is null ? null : (await WithFindingsAsync([scorecard], cancellationToken))[0];
    }

    public void AddScorecard(InterviewScorecard scorecard, IReadOnlyList<ScorecardFinding> findings, IReadOnlyList<ScorecardNote> notes)
    {
        context.InterviewScorecards.Add(scorecard);
        context.ScorecardFindings.AddRange(findings);
        context.ScorecardNotes.AddRange(notes);
    }

    private async Task<IReadOnlyList<StoredScorecard>> WithFindingsAsync(List<InterviewScorecard> scorecards, CancellationToken cancellationToken)
    {
        List<Guid> ids = [.. scorecards.Select(s => s.Id)];
        List<ScorecardFinding> findings = await context.ScorecardFindings.AsNoTracking().Where(f => ids.Contains(f.ScorecardId)).ToListAsync(cancellationToken);
        List<ScorecardNote> notes = await context.ScorecardNotes.AsNoTracking().Where(n => ids.Contains(n.ScorecardId)).ToListAsync(cancellationToken);
        return
        [
            .. scorecards.Select(s => new StoredScorecard(
                s,
                [.. findings.Where(f => f.ScorecardId == s.Id).OrderBy(f => f.Place)],
                notes.Where(n => n.ScorecardId == s.Id).ToDictionary(n => n.CriterionId, n => n.Note))),
        ];
    }

    private void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A row is held only inside a transaction.");
        }
    }
}
