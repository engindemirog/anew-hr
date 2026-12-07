using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// An application event a Recruiting write path reports (spec 0024, Clarify, When an event is queued): its type, when it
/// happened, the position (by id; the outbox reads its business id), the candidate's business id and the stage codes.
/// </summary>
public sealed record WebhookEventDraft(WebhookEventType Type, DateTimeOffset OccurredAt, Guid PositionId, string CandidateBusinessId, ApplicationStage? Stage, ApplicationStage? From, ApplicationStage? To)
{
    public static WebhookEventDraft Created(DateTimeOffset at, Guid positionId, string candidateBusinessId, ApplicationStage stage) =>
        new(WebhookEventType.ApplicationCreated, at, positionId, candidateBusinessId, stage, null, null);

    public static WebhookEventDraft StageChanged(DateTimeOffset at, Guid positionId, string candidateBusinessId, ApplicationStage from, ApplicationStage to) =>
        new(WebhookEventType.ApplicationStageChanged, at, positionId, candidateBusinessId, null, from, to);

    public override string ToString() => $"{nameof(WebhookEventDraft)} {{ Type = {Type} }}";
}

/// <summary>
/// The Integrations module's published port (spec 0024, Requirement 3; AC-3; plan A-6): Recruiting reports an added
/// application or a stage move here, inside its own transaction. For each draft the outbox adds one event and one
/// delivery per <i>Active</i> endpoint of the organization subscribed to its type — to the unit of work only, so the
/// caller's save commits them with its action or nothing at all. It reads the subscribed endpoints with a share lock:
/// a disable or delete committing meanwhile waits for the action, then cancels what it queued. No subscriber: nothing
/// is added. Nothing an endpoint answers ever reaches the caller.
/// </summary>
public interface IWebhookOutbox
{
    Task QueueAsync(WebhookEventDraft draft, CancellationToken cancellationToken);

    Task QueueManyAsync(IReadOnlyList<WebhookEventDraft> drafts, CancellationToken cancellationToken);
}
