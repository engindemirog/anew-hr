using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

/// <summary>Only appends; the call's handler saves it before the page is answered (S6).</summary>
internal sealed class IntegrationCallLog(AnewHrDbContext context) : IIntegrationCallLog
{
    public void Append(IntegrationCallRecord record) => context.IntegrationCallRecords.Add(record);
}
