using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.CandidateEngine;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// Spec 0018's tables in memory, saved through the match store's unit of work (<see cref="KitUnitOfWork"/>): pending adds
/// land on save, a failed transaction drops them. Holds and locks require an open transaction, as the database does.
/// </summary>
public sealed class InMemoryKitStore(InMemoryMatchStore match) : IInterviewKitRepository
{
    private readonly List<Action> _pending = [];
    private long _sequence;

    public Dictionary<Guid, (Guid ClaimId, DateTimeOffset StartedAt)> Claims { get; } = [];

    public List<(InterviewQuestionRun Run, long Sequence)> Runs { get; } = [];

    public List<InterviewQuestionSuggestion> Suggestions { get; } = [];

    public List<InterviewQuestionSuggestionText> Texts { get; } = [];

    public List<InterviewQuestionDecision> Decisions { get; } = [];

    public List<(InterviewKitQuestion Question, long Sequence)> Questions { get; } = [];

    public List<InterviewKitQuestionRemoval> Removals { get; } = [];

    public List<(InterviewScorecard Scorecard, IReadOnlyList<ScorecardFinding> Findings, IReadOnlyList<ScorecardNote> Notes, long Sequence)> Scorecards { get; } = [];

    public List<string> Calls { get; } = [];

    public bool HasPending => _pending.Count > 0;

    /// <summary>Runs when the application lock is granted: what another transaction committed while this one waited for it.</summary>
    public Action? OnLock { get; set; }

    public Task<bool> TryClaimAsync(Guid applicationId, Guid claimId, DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken)
    {
        Calls.Add("claim");
        if (Claims.TryGetValue(applicationId, out var held) && held.StartedAt >= staleBefore)
        {
            return Task.FromResult(false);
        }

        Claims[applicationId] = (claimId, now);
        return Task.FromResult(true);
    }

    public Task<bool> IsClaimedAsync(Guid applicationId, DateTimeOffset staleBefore, CancellationToken cancellationToken) =>
        Task.FromResult(Claims.TryGetValue(applicationId, out var held) && held.StartedAt >= staleBefore);

    public Task ReleaseAsync(Guid applicationId, Guid claimId, CancellationToken cancellationToken)
    {
        Calls.Add("release");
        if (Claims.TryGetValue(applicationId, out var held) && held.ClaimId == claimId)
        {
            Claims.Remove(applicationId);
        }

        return Task.CompletedTask;
    }

    public Task<bool> LockApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        Calls.Add("lock-application");
        RequireTransaction();
        OnLock?.Invoke();
        return Task.FromResult(match.Subject?.ApplicationId == applicationId);
    }

    public void AddRun(InterviewQuestionRun run, IReadOnlyList<InterviewQuestionSuggestion> suggestions, IReadOnlyList<InterviewQuestionSuggestionText> texts) => _pending.Add(() =>
    {
        Runs.Add((run, ++_sequence));
        Suggestions.AddRange(suggestions);
        Texts.AddRange(texts);
    });

    public Task<InterviewQuestionRun?> NewestRunAsync(Guid applicationId, CancellationToken cancellationToken) =>
        Task.FromResult(Runs.Where(r => r.Run.ApplicationId == applicationId).OrderByDescending(r => r.Sequence).Select(r => r.Run).FirstOrDefault());

    public Task<IReadOnlyList<StoredKitSuggestion>> SuggestionsAsync(Guid runId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredKitSuggestion>>(
        [
            .. Suggestions.Where(s => s.RunId == runId).OrderBy(s => s.Place)
                .Select(s => new StoredKitSuggestion(s, Texts.SingleOrDefault(t => t.SuggestionId == s.Id)?.Sealed, Decisions.Any(d => d.SuggestionId == s.Id))),
        ]);

    public Task<(InterviewQuestionSuggestion Suggestion, InterviewQuestionRun Run)?> FindSuggestionAsync(Guid suggestionId, CancellationToken cancellationToken)
    {
        InterviewQuestionSuggestion? suggestion = Suggestions.SingleOrDefault(s => s.Id == suggestionId);
        return Task.FromResult<(InterviewQuestionSuggestion, InterviewQuestionRun)?>(suggestion is null ? null : (suggestion, Runs.Single(r => r.Run.Id == suggestion.RunId).Run));
    }

    public Task<bool> IsDecidedAsync(Guid suggestionId, CancellationToken cancellationToken) => Task.FromResult(Decisions.Any(d => d.SuggestionId == suggestionId));

    public Task<byte[]?> HoldSuggestionTextAsync(Guid suggestionId, CancellationToken cancellationToken)
    {
        Calls.Add("hold-text");
        RequireTransaction();
        return Task.FromResult(Texts.SingleOrDefault(t => t.SuggestionId == suggestionId)?.Sealed);
    }

    public void AddDecision(InterviewQuestionDecision decision, InterviewKitQuestion? question) => _pending.Add(() =>
    {
        if (Decisions.Any(d => d.SuggestionId == decision.SuggestionId))
        {
            throw new InvalidOperationException("One decision per suggestion (primary key).");
        }

        Decisions.Add(decision);
        if (question is not null)
        {
            Questions.Add((question, ++_sequence));
        }
    });

    public void AddKitQuestion(InterviewKitQuestion question) => _pending.Add(() => Questions.Add((question, ++_sequence)));

    public Task<IReadOnlyList<InterviewKitQuestion>> KitQuestionsAsync(Guid applicationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InterviewKitQuestion>>(
            [.. Questions.Where(q => q.Question.ApplicationId == applicationId && Removals.All(r => r.QuestionId != q.Question.Id)).OrderBy(q => q.Sequence).Select(q => q.Question)]);

    public Task<InterviewKitQuestion?> FindKitQuestionAsync(Guid questionId, CancellationToken cancellationToken) =>
        Task.FromResult(Questions.Select(q => q.Question).SingleOrDefault(q => q.Id == questionId));

    public Task<bool> IsRemovedAsync(Guid questionId, CancellationToken cancellationToken) => Task.FromResult(Removals.Any(r => r.QuestionId == questionId));

    public void AddRemoval(InterviewKitQuestionRemoval removal) => _pending.Add(() => Removals.Add(removal));

    public Task<IReadOnlyList<StoredScorecard>> ShownScorecardsAsync(Guid applicationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredScorecard>>(
        [
            .. Scorecards.Where(s => s.Scorecard.ApplicationId == applicationId && Scorecards.All(o => o.Scorecard.ReplacesId != s.Scorecard.Id))
                .OrderByDescending(s => s.Sequence).Select(Stored),
        ]);

    public Task<StoredScorecard?> FindShownScorecardAsync(Guid scorecardId, CancellationToken cancellationToken) =>
        Task.FromResult(Scorecards.Where(s => s.Scorecard.Id == scorecardId && Scorecards.All(o => o.Scorecard.ReplacesId != scorecardId)).Select(Stored).SingleOrDefault());

    public void AddScorecard(InterviewScorecard scorecard, IReadOnlyList<ScorecardFinding> findings, IReadOnlyList<ScorecardNote> notes) => _pending.Add(() =>
    {
        if (scorecard.ReplacesId is { } replaced && Scorecards.Any(s => s.Scorecard.ReplacesId == replaced))
        {
            throw new InvalidOperationException("A scorecard is replaced once (unique).");
        }

        Scorecards.Add((scorecard, findings, notes, ++_sequence));
    });

    /// <summary>Deletes the suggestion words read from a CV, as the cascade does when that CV is replaced or removed.</summary>
    public void DeleteTextsOf(Guid cvId) => Texts.RemoveAll(t => t.CvId == cvId);

    internal void Save()
    {
        foreach (Action add in _pending)
        {
            add();
        }

        _pending.Clear();
    }

    internal void Drop() => _pending.Clear();

    private static StoredScorecard Stored((InterviewScorecard Scorecard, IReadOnlyList<ScorecardFinding> Findings, IReadOnlyList<ScorecardNote> Notes, long Sequence) s) =>
        new(s.Scorecard, s.Findings, s.Notes.ToDictionary(n => n.CriterionId, n => n.Note));

    private void RequireTransaction()
    {
        if (!match.HasOpenTransaction)
        {
            throw new InvalidOperationException("A row is held only inside a transaction.");
        }
    }
}

/// <summary>One unit of work over the match store and the kit store: the match store's transaction, both stores saved together.</summary>
public sealed class KitUnitOfWork(InMemoryMatchStore match, InMemoryKitStore kits) : IUnitOfWork
{
    public bool HasOpenTransaction => match.HasOpenTransaction;

    public bool HasPendingChanges => match.HasPendingChanges || kits.HasPending;

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await match.InTransactionAsync(work, cancellationToken);
        }
        catch
        {
            kits.Drop();
            throw;
        }
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        await match.SaveChangesAsync(cancellationToken);
        kits.Save();
    }
}
