using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>Where a kit question came from (spec 0018). Stored by name.</summary>
public enum KitQuestionOrigin
{
    /// <summary>An engine suggestion accepted as it was.</summary>
    EngineAccepted,

    /// <summary>An engine suggestion edited and accepted.</summary>
    EngineEdited,

    /// <summary>Written by a person.</summary>
    Human,
}

/// <summary>
/// One question of an application's interview kit (spec 0018, Clarify, Human in the loop; BR-01, BR-10): the criterion it is
/// for, its origin (and the suggestion, when it came from one), the question and the optional listen-for line as a person
/// adopted or wrote them, who added it and when. The organization's own interview text: it stays after the CV changes.
/// Append-only — never edited; a person removes it (<see cref="InterviewKitQuestionRemoval"/>) and adds another.
/// </summary>
public sealed class InterviewKitQuestion : ITenantOwned
{
    public const int MaxPerApplication = 40;

    private InterviewKitQuestion()
    {
        Question = string.Empty;
    }

    public InterviewKitQuestion(
        Guid id, Guid tenantId, Guid applicationId, Guid criterionId, KitQuestionOrigin origin, Guid? suggestionId, string question, string? listenFor, Guid addedByUserId, DateTimeOffset addedAt)
    {
        if (!Enum.IsDefined(origin) || (origin == KitQuestionOrigin.Human) != (suggestionId is null))
        {
            throw new ArgumentException("A human question has no suggestion; an engine one has its suggestion.", nameof(suggestionId));
        }

        if (!InterviewTexts.IsQuestion(question) || (listenFor is not null && !InterviewTexts.IsListenFor(listenFor)) || (origin != KitQuestionOrigin.Human && listenFor is null))
        {
            throw new ArgumentOutOfRangeException(nameof(question), "Question 10–500, listen-for 10–300 characters, no line break; the validator refuses it first.");
        }

        Id = id;
        TenantId = tenantId;
        ApplicationId = applicationId;
        CriterionId = criterionId;
        Origin = origin;
        SuggestionId = suggestionId;
        Question = question.Trim();
        ListenFor = listenFor?.Trim();
        AddedByUserId = addedByUserId;
        AddedAt = addedAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid ApplicationId { get; private set; }

    public Guid CriterionId { get; private set; }

    public KitQuestionOrigin Origin { get; private set; }

    public Guid? SuggestionId { get; private set; }

    public string Question { get; private set; }

    public string? ListenFor { get; private set; }

    public Guid AddedByUserId { get; private set; }

    public DateTimeOffset AddedAt { get; private set; }

    /// <summary>Orders an application's kit questions (database identity).</summary>
    public long Sequence { get; private set; }

    public override string ToString() => $"{nameof(InterviewKitQuestion)} {{ Id = {Id}, CriterionId = {CriterionId}, Origin = {Origin} }}";
}

/// <summary>A kit question taken out of the kit (spec 0018): kept on record, no longer shown. One per question, append-only.</summary>
public sealed class InterviewKitQuestionRemoval : ITenantOwned
{
    private InterviewKitQuestionRemoval()
    {
    }

    public InterviewKitQuestionRemoval(Guid questionId, Guid tenantId, Guid actorUserId, DateTimeOffset at)
    {
        QuestionId = questionId;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        At = at.ToUniversalTime();
    }

    public Guid QuestionId { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid ActorUserId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public override string ToString() => $"{nameof(InterviewKitQuestionRemoval)} {{ QuestionId = {QuestionId} }}";
}
