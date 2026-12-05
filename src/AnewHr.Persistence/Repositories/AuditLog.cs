using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

/// <summary>Only appends; the entry and its rationale are saved in the transaction of the decision they record (S6).</summary>
internal sealed class AuditLog(AnewHrDbContext context) : IAuditLog
{
    public void Append(AuditLogEntry entry, AuditRationale rationale)
    {
        context.AuditLogEntries.Add(entry);
        context.AuditRationales.Add(rationale);
    }
}
