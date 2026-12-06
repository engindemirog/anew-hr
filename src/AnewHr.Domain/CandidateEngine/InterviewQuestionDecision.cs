using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>What a person did with an engine suggestion (spec 0018, Clarify, Human in the loop). Stored by name.</summary>
public enum InterviewQuestionDecisionKind
{
    Accepted,
    AcceptedWithChanges,
    Dismissed,
}

/// <summary>
/// The one decision on a suggestion (spec 0018; BR-01, BR-10): accepted, accepted with changes or dismissed, by whom and
/// when, and the kit question an acceptance made. One per suggestion (its key), append-only, counted later by the
/// transparency report (B-6). The suggestion itself never changes.
/// </summary>
public sealed class InterviewQuestionDecision : ITenantOwned
{
    private InterviewQuestionDecision()
    {
    }

    public InterviewQuestionDecision(Guid suggestionId, Guid tenantId, InterviewQuestionDecisionKind kind, Guid? kitQuestionId, Guid actorUserId, DateTimeOffset at)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if ((kind == InterviewQuestionDecisionKind.Dismissed) != (kitQuestionId is null))
        {
            throw new ArgumentException("An acceptance makes a kit question; a dismissal makes none.", nameof(kitQuestionId));
        }

        SuggestionId = suggestionId;
        TenantId = tenantId;
        Kind = kind;
        KitQuestionId = kitQuestionId;
        ActorUserId = actorUserId;
        At = at.ToUniversalTime();
    }

    public Guid SuggestionId { get; private set; }

    public Guid TenantId { get; private set; }

    public InterviewQuestionDecisionKind Kind { get; private set; }

    public Guid? KitQuestionId { get; private set; }

    public Guid ActorUserId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public override string ToString() => $"{nameof(InterviewQuestionDecision)} {{ SuggestionId = {SuggestionId}, Kind = {Kind} }}";
}
