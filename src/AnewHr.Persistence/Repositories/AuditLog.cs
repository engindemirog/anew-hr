using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Only appends; the entry and its rationale are saved in the transaction of the decision they record (S6). It is
/// also the one place in persistence that reads entries back, untracked, for an application's history, so no other
/// type touches them (AuditAppendOnlyTests).
/// </summary>
internal sealed class AuditLog(AnewHrDbContext context) : IAuditLog
{
    public void Append(AuditLogEntry entry, AuditRationale rationale)
    {
        if (!entry.Action.IsApplicationDecision() || rationale.AuditEntryId != entry.Id)
        {
            throw new ArgumentException("A rationale belongs to its own decision on an application.", nameof(rationale));
        }

        context.AuditLogEntries.Add(entry);
        context.AuditRationales.Add(rationale);
    }

    /// <summary>An engine call or an engine provider set-up change with its details (spec 0013); no rationale.</summary>
    public void Append(AuditLogEntry entry, AuditEngineDetail detail)
    {
        if (!entry.Action.IsEngineAction() || detail.AuditEntryId != entry.Id)
        {
            throw new ArgumentException("Engine details belong to their own engine entry.", nameof(detail));
        }

        context.AuditLogEntries.Add(entry);
        context.AuditEngineDetails.Add(detail);
    }

    /// <summary>The application's entries in the order written (their sequence), each with its rationale (tenant filter, A7).</summary>
    internal async Task<List<StoredHistoryLine>> HistoryAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var entries = await (from entry in context.AuditLogEntries.AsNoTracking()
                             join rationale in context.AuditRationales.AsNoTracking() on entry.Id equals rationale.AuditEntryId
                             where entry.ApplicationId == applicationId
                             orderby entry.Sequence
                             select new { entry.At, entry.ActorUserId, entry.Action, entry.FromStage, entry.ToStage, entry.ArchiveReason, rationale.Text })
            .ToListAsync(cancellationToken);
        return [.. entries.Select(e => new StoredHistoryLine(e.At, e.ActorUserId, ActionOf(e.Action), e.FromStage, e.ToStage!.Value, e.ArchiveReason, e.Text))];
    }

    private static ApplicationHistoryAction ActionOf(AuditAction action) => action switch
    {
        AuditAction.ApplicationMoved => ApplicationHistoryAction.Moved,
        AuditAction.ApplicationArchived => ApplicationHistoryAction.Archived,
        AuditAction.ApplicationRestored => ApplicationHistoryAction.Restored,
        _ => throw new InvalidOperationException($"{action} is not an application action."),
    };
}
