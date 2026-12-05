using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Only appends; the record is saved in the transaction that added the application (S6). Spec 0011: it is also the
/// one place in persistence that reads the records back, untracked, as the first line of an application's history,
/// so no other type touches them (AuditAppendOnlyTests).
/// </summary>
internal sealed class ApplicationChangeLog(AnewHrDbContext context) : IApplicationChangeLog
{
    public void Append(ApplicationChangeRecord record) => context.ApplicationChangeRecords.Add(record);

    /// <summary>The application's "added" record as a history line (tenant filter, A7).</summary>
    internal Task<List<StoredHistoryLine>> AddedAsync(Guid applicationId, CancellationToken cancellationToken) =>
        context.ApplicationChangeRecords.AsNoTracking()
            .Where(r => r.ApplicationId == applicationId && r.Kind == ApplicationChangeKind.Created)
            .OrderBy(r => r.At).ThenBy(r => r.Id)
            .Select(r => new StoredHistoryLine(r.At, r.ActorUserId, ApplicationHistoryAction.Added, null, r.NewStage, null, null))
            .ToListAsync(cancellationToken);
}
