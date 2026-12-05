using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// The one decision on one engine suggestion (spec 0014, Requirement 8; BR-10, S6): who, when, which suggestion, the
/// kind, and the criterion an acceptance created. Append-only (a database trigger refuses change and removal), one per
/// suggestion (its key is the suggestion's), and it holds no free text: the suggestion keeps the engine's words, the
/// criterion keeps the human's.
/// </summary>
public sealed class SuggestionDecision : ITenantOwned
{
    private SuggestionDecision()
    {
    }

    private SuggestionDecision(Guid suggestionId, Guid tenantId, SuggestionDecisionKind kind, Guid actorUserId, DateTimeOffset decidedAt, Guid? criterionId)
    {
        SuggestionId = suggestionId;
        TenantId = tenantId;
        Kind = kind;
        ActorUserId = actorUserId;
        DecidedAt = decidedAt;
        CriterionId = criterionId;
    }

    /// <summary>An acceptance: <paramref name="changed"/> when the human's text, type or note differs from the suggestion.</summary>
    public static SuggestionDecision Accept(CriterionSuggestion suggestion, Guid actorUserId, DateTimeOffset at, Guid criterionId, bool changed) =>
        new(suggestion.Id, suggestion.TenantId, changed ? SuggestionDecisionKind.AcceptedWithChanges : SuggestionDecisionKind.Accepted, actorUserId, at, criterionId);

    public static SuggestionDecision Dismiss(CriterionSuggestion suggestion, Guid actorUserId, DateTimeOffset at) =>
        new(suggestion.Id, suggestion.TenantId, SuggestionDecisionKind.Dismissed, actorUserId, at, null);

    public Guid SuggestionId { get; private set; }

    public Guid TenantId { get; private set; }

    public SuggestionDecisionKind Kind { get; private set; }

    public Guid ActorUserId { get; private set; }

    public DateTimeOffset DecidedAt { get; private set; }

    /// <summary>The criterion an acceptance added; none for a dismissal.</summary>
    public Guid? CriterionId { get; private set; }
}
