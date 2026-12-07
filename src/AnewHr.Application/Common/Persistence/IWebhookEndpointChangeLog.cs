using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of webhook endpoint changes (spec 0024, AC-7; S6). It can only grow.</summary>
public interface IWebhookEndpointChangeLog
{
    void Append(WebhookEndpointChangeRecord record);
}
