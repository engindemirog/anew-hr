using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

/// <summary>Only appends; the record is saved in the transaction that added the application (S6).</summary>
internal sealed class ApplicationChangeLog(AnewHrDbContext context) : IApplicationChangeLog
{
    public void Append(ApplicationChangeRecord record) => context.ApplicationChangeRecords.Add(record);
}
