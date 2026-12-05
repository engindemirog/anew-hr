using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// The engine's criteria suggestions of the signed-in organization's positions (spec 0014): answers are added, never
/// changed; the newest answer of a position is its list.
/// </summary>
public interface ICriteriaSuggestionRepository
{
    void Add(CriteriaSuggestionRun run);

    /// <summary>
    /// Holds the position's row for the rest of the transaction (<c>FOR UPDATE</c>, tenant written explicitly) and reads
    /// its status as committed now, not as an earlier read of this unit of work saw it; none for an unknown position.
    /// </summary>
    Task<PositionStatus?> LockPositionStatusAsync(Guid positionId, CancellationToken cancellationToken);

    /// <summary>The position's newest answer with its suggestions, read only; none when nobody asked yet.</summary>
    Task<CriteriaSuggestionRun?> NewestAsync(Guid positionId, CancellationToken cancellationToken);

    /// <summary>The decisions taken on any of <paramref name="suggestionIds"/>, by suggestion.</summary>
    Task<IReadOnlyDictionary<Guid, SuggestionDecisionKind>> DecisionsAsync(IReadOnlyCollection<Guid> suggestionIds, CancellationToken cancellationToken);

    /// <summary>
    /// A suggestion of this position's answers with where it stands, read only; none for a suggestion of another position
    /// or organization, exactly as for an unknown id.
    /// </summary>
    Task<SuggestionState?> FindAsync(Guid positionId, Guid suggestionId, CancellationToken cancellationToken);
}

/// <param name="IsNewest">The suggestion belongs to the position's newest answer; an undecided one of an older answer is replaced.</param>
/// <param name="IsDecided">A decision on it is already recorded.</param>
public sealed record SuggestionState(CriterionSuggestion Suggestion, bool IsNewest, bool IsDecided);
