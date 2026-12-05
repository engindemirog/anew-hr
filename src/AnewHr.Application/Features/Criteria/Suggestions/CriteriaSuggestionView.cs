using AnewHr.Application.Features.Positions.Queries.GetPosition;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Criteria.Suggestions;

/// <summary>
/// A position's engine suggestions as HR sees them (spec 0014, Requirement 3): the newest answer, or none when nobody
/// asked yet. Older answers are not shown: their undecided suggestions are replaced.
/// </summary>
public sealed record CriteriaSuggestionsView(SuggestionRunView? Latest)
{
    // Its own text, as every record of the feature (VERIFY round 1, L-1).
    public override string ToString() => $"{nameof(CriteriaSuggestionsView)} {{ Latest = {Latest} }}";
}

/// <summary>
/// The newest answer: the model and time it was made, how many suggestions were set aside, how many were decided and how,
/// and the suggestions still to review, in the engine's order.
/// </summary>
public sealed record SuggestionRunView(
    Guid Id,
    string Model,
    DateTimeOffset RequestedAt,
    int SetAsideCount,
    int Accepted,
    int AcceptedWithChanges,
    int Dismissed,
    IReadOnlyList<SuggestionView> Pending)
{
    public override string ToString() => $"{nameof(SuggestionRunView)} {{ Id = {Id}, Pending = {Pending.Count}, SetAside = {SetAsideCount} }}";
}

/// <summary>One suggestion to review: the engine's text, type, note and the posting passage it rests on, as written.</summary>
public sealed record SuggestionView(Guid Id, string Text, CriterionType Type, string Note, string Passage)
{
    /// <summary>Engine content about HR's posting: never printed (docs/security.md, Logs).</summary>
    public override string ToString() => $"{nameof(SuggestionView)} {{ Id = {Id}, Type = {Type} }}";
}

/// <summary>An acceptance answers the position's details with the new criterion and the suggestions as they now stand.</summary>
public sealed record AcceptedSuggestion(PositionDetails Position, CriteriaSuggestionsView Suggestions)
{
    public override string ToString() => $"{nameof(AcceptedSuggestion)} {{ Position = {Position.Id} }}";
}
