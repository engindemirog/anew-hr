using AnewHr.Domain.Common;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Domain.Integrations;

/// <summary>
/// One queued event (spec 0024, Clarify, What an event carries; AC-4; S2, S6): its id (the receiver's idempotency key),
/// type, the time it happened (UTC, to the second) and the masked identifiers and stage codes of the application —
/// nothing else, so no body can carry more. Append-only: written once in the action's transaction, never changed (the
/// database refuses UPDATE, DELETE and TRUNCATE). Business ids are kept as text, with no key to the candidate or the
/// position, so a candidate's deletion is never blocked by an event (plan A-6).
/// </summary>
public sealed class WebhookEvent : ITenantOwned
{
    /// <summary>A business id is short (<c>POZ-2026-001</c>, <c>A-0042</c>); the column bounds it.</summary>
    public const int BusinessIdMaxLength = 32;

    private WebhookEvent()
    {
        PositionBusinessId = CandidateBusinessId = string.Empty;
    }

    private WebhookEvent(Guid id, Guid tenantId, WebhookEventType type, DateTimeOffset occurredAt, string positionBusinessId, string candidateBusinessId, ApplicationStage? stage, ApplicationStage? fromStage, ApplicationStage? toStage)
    {
        Id = id;
        TenantId = tenantId;
        Type = type;
        OccurredAt = ToSecond(occurredAt);
        PositionBusinessId = positionBusinessId;
        CandidateBusinessId = candidateBusinessId;
        Stage = stage;
        FromStage = fromStage;
        ToStage = toStage;
    }

    /// <summary>An application was added: it starts in <paramref name="stage"/>.</summary>
    public static WebhookEvent ApplicationCreated(Guid id, Guid tenantId, DateTimeOffset occurredAt, string positionBusinessId, string candidateBusinessId, ApplicationStage stage) =>
        new(id, tenantId, WebhookEventType.ApplicationCreated, occurredAt, positionBusinessId, candidateBusinessId, stage, null, null);

    /// <summary>An application moved one stage, forward or back.</summary>
    public static WebhookEvent StageChanged(Guid id, Guid tenantId, DateTimeOffset occurredAt, string positionBusinessId, string candidateBusinessId, ApplicationStage from, ApplicationStage to)
    {
        if (from == to)
        {
            throw new ArgumentException("A stage change moves the application.", nameof(to));
        }

        return new WebhookEvent(id, tenantId, WebhookEventType.ApplicationStageChanged, occurredAt, positionBusinessId, candidateBusinessId, null, from, to);
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public WebhookEventType Type { get; }

    /// <summary>UTC, to the second.</summary>
    public DateTimeOffset OccurredAt { get; }

    public string PositionBusinessId { get; }

    public string CandidateBusinessId { get; }

    /// <summary>The stage an added application starts in; none for a stage change.</summary>
    public ApplicationStage? Stage { get; }

    public ApplicationStage? FromStage { get; }

    public ApplicationStage? ToStage { get; }

    private static DateTimeOffset ToSecond(DateTimeOffset at)
    {
        DateTimeOffset utc = at.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }

    /// <summary>The business ids are masked identifiers, but a log names the event by its id only.</summary>
    public override string ToString() => $"{nameof(WebhookEvent)} {{ Id = {Id}, Type = {Type} }}";
}
