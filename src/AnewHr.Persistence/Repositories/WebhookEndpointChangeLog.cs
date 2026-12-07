using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

/// <summary>Only appends; the record is saved with the change it describes, in the same unit of work (S6).</summary>
internal sealed class WebhookEndpointChangeLog(AnewHrDbContext context) : IWebhookEndpointChangeLog
{
    public void Append(WebhookEndpointChangeRecord record) => context.WebhookEndpointChangeRecords.Add(record);
}
