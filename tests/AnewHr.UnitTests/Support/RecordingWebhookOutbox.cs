using AnewHr.Application.Common.Integrations;

namespace AnewHr.UnitTests.Support;

/// <summary>Spec 0024: records what a write path queues; the persistence outbox is proven on PostgreSQL.</summary>
public sealed class RecordingWebhookOutbox : IWebhookOutbox
{
    public List<WebhookEventDraft> Queued { get; } = [];

    public Task QueueAsync(WebhookEventDraft draft, CancellationToken cancellationToken)
    {
        Queued.Add(draft);
        return Task.CompletedTask;
    }

    public Task QueueManyAsync(IReadOnlyList<WebhookEventDraft> drafts, CancellationToken cancellationToken)
    {
        Queued.AddRange(drafts);
        return Task.CompletedTask;
    }
}
