using AnewHr.Domain.CandidateEngine;

namespace AnewHr.Application.Common.Persistence;

/// <summary>A kit suggestion with its sealed words, if they still exist, and whether it was decided.</summary>
public sealed record StoredKitSuggestion(InterviewQuestionSuggestion Suggestion, byte[]? Sealed, bool Decided)
{
    public override string ToString() => $"{nameof(StoredKitSuggestion)} {{ Id = {Suggestion.Id}, Decided = {Decided}, Text = {Sealed is not null} }}";
}

/// <summary>A scorecard with its findings in the criteria's order and its notes by criterion.</summary>
public sealed record StoredScorecard(InterviewScorecard Scorecard, IReadOnlyList<ScorecardFinding> Findings, IReadOnlyDictionary<Guid, string> Notes)
{
    /// <summary>Notes are user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(StoredScorecard)} {{ Id = {Scorecard.Id}, Findings = {Findings.Count} }}";
}

/// <summary>
/// The interview kit's own tables (spec 0018), current organization only (A7): runs, suggestions and decisions, kit
/// questions and removals, scorecards with findings and notes (all append-only); the suggestions' sealed words (deleted
/// with the CV); and the "already running" claim. Raw statements write the tenant explicitly (Known traps); no lock is
/// ever taken on an append-only table (a lock needs the UPDATE right).
/// </summary>
public interface IInterviewKitRepository
{
    /// <summary>
    /// Claims the application for one question request (<c>INSERT … ON CONFLICT … DO UPDATE … WHERE started_at &lt; stale</c>):
    /// false while another claim younger than <paramref name="staleBefore"/> holds it. An autocommit statement.
    /// </summary>
    Task<bool> TryClaimAsync(Guid applicationId, Guid claimId, DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken);

    /// <summary>Releases the claim, only if it is still this one.</summary>
    Task ReleaseAsync(Guid applicationId, Guid claimId, CancellationToken cancellationToken);

    /// <summary>Whether a claim younger than <paramref name="staleBefore"/> holds the application: a request is running (read only).</summary>
    Task<bool> IsClaimedAsync(Guid applicationId, DateTimeOffset staleBefore, CancellationToken cancellationToken);

    /// <summary>Holds the application's row <c>FOR NO KEY UPDATE</c> until the transaction ends (plan amendment A-8); false when not found.</summary>
    Task<bool> LockApplicationAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>Adds a run with its suggestions and their sealed words, saved with the unit of work.</summary>
    void AddRun(InterviewQuestionRun run, IReadOnlyList<InterviewQuestionSuggestion> suggestions, IReadOnlyList<InterviewQuestionSuggestionText> texts);

    /// <summary>The application's newest run; none when questions were never suggested.</summary>
    Task<InterviewQuestionRun?> NewestRunAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>A run's suggestions in the engine's order, with their sealed words while they exist and whether each was decided.</summary>
    Task<IReadOnlyList<StoredKitSuggestion>> SuggestionsAsync(Guid runId, CancellationToken cancellationToken);

    /// <summary>A suggestion with its run; none when unknown in the organization.</summary>
    Task<(InterviewQuestionSuggestion Suggestion, InterviewQuestionRun Run)?> FindSuggestionAsync(Guid suggestionId, CancellationToken cancellationToken);

    Task<bool> IsDecidedAsync(Guid suggestionId, CancellationToken cancellationToken);

    /// <summary>Holds a suggestion's sealed words <c>FOR SHARE</c> (a CV replace waits) and answers them; none once deleted with the CV.</summary>
    Task<byte[]?> HoldSuggestionTextAsync(Guid suggestionId, CancellationToken cancellationToken);

    /// <summary>Appends a decision and, for an acceptance, its kit question, saved with the unit of work.</summary>
    void AddDecision(InterviewQuestionDecision decision, InterviewKitQuestion? question);

    void AddKitQuestion(InterviewKitQuestion question);

    /// <summary>The application's kit questions not removed, in the order added.</summary>
    Task<IReadOnlyList<InterviewKitQuestion>> KitQuestionsAsync(Guid applicationId, CancellationToken cancellationToken);

    Task<InterviewKitQuestion?> FindKitQuestionAsync(Guid questionId, CancellationToken cancellationToken);

    Task<bool> IsRemovedAsync(Guid questionId, CancellationToken cancellationToken);

    void AddRemoval(InterviewKitQuestionRemoval removal);

    /// <summary>The application's shown scorecards — those no other replaces — newest first.</summary>
    Task<IReadOnlyList<StoredScorecard>> ShownScorecardsAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>
    /// A shown scorecard (none replaces it) with its findings and notes; none when unknown in the organization or replaced —
    /// a replaced scorecard is stored but not read (its history: B-123; VERIFY round 1 Info-3).
    /// </summary>
    Task<StoredScorecard?> FindShownScorecardAsync(Guid scorecardId, CancellationToken cancellationToken);

    /// <summary>Appends a scorecard with its findings and notes, saved with the unit of work.</summary>
    void AddScorecard(InterviewScorecard scorecard, IReadOnlyList<ScorecardFinding> findings, IReadOnlyList<ScorecardNote> notes);
}
