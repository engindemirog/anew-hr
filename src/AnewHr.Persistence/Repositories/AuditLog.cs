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
    public void Append(AuditLogEntry entry, AuditRationale? rationale)
    {
        if (!entry.Action.IsApplicationDecision() || (rationale is not null && rationale.AuditEntryId != entry.Id))
        {
            throw new ArgumentException("A rationale belongs to its own decision on an application.", nameof(rationale));
        }

        // Spec 0020: only a forward move with its reason may come without a text (its note was not written).
        if (rationale is null && entry.MoveReason is null)
        {
            throw new ArgumentException("A decision without a move reason needs its rationale.", nameof(rationale));
        }

        context.AuditLogEntries.Add(entry);
        if (rationale is not null)
        {
            context.AuditRationales.Add(rationale);
        }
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

    /// <summary>An export of a position's applications with its counts (spec 0021); no rationale, no text.</summary>
    public void Append(AuditLogEntry entry, AuditExportDetail detail)
    {
        if (!entry.Action.IsExport() || detail.AuditEntryId != entry.Id)
        {
            throw new ArgumentException("Export details belong to their own export entry.", nameof(detail));
        }

        context.AuditLogEntries.Add(entry);
        context.AuditExportDetails.Add(detail);
    }

    /// <summary>An import of candidates with its count (spec 0022); no rationale, no text.</summary>
    public void Append(AuditLogEntry entry, AuditImportDetail detail)
    {
        if (!entry.Action.IsImport() || detail.AuditEntryId != entry.Id)
        {
            throw new ArgumentException("Import details belong to their own import entry.", nameof(detail));
        }

        context.AuditLogEntries.Add(entry);
        context.AuditImportDetails.Add(detail);
    }

    /// <summary>
    /// The application's entries in the order written (their sequence), each with its rationale or note — a left join,
    /// since a forward move without a note has none (spec 0020) — its move reason, and for a bulk move the number of
    /// entries its batch wrote (tenant filter, A7).
    /// </summary>
    internal async Task<List<StoredHistoryLine>> HistoryAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var entries = await (from entry in context.AuditLogEntries.AsNoTracking()
                             join rationale in context.AuditRationales.AsNoTracking() on entry.Id equals rationale.AuditEntryId into texts
                             from rationale in texts.DefaultIfEmpty()
                             where entry.ApplicationId == applicationId
                             orderby entry.Sequence
                             select new { entry.At, entry.ActorUserId, entry.Action, entry.FromStage, entry.ToStage, entry.ArchiveReason, entry.MoveReason, entry.BulkMoveId, Text = rationale == null ? null : rationale.Text })
            .ToListAsync(cancellationToken);
        Guid[] bulks = [.. entries.Where(e => e.BulkMoveId != null).Select(e => e.BulkMoveId!.Value).Distinct()];
        Dictionary<Guid, int> sizes = bulks.Length == 0
            ? []
            : await context.AuditLogEntries.AsNoTracking()
                .Where(e => e.BulkMoveId != null && bulks.Contains(e.BulkMoveId.Value))
                .GroupBy(e => e.BulkMoveId!.Value)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        return [.. entries.Select(e => new StoredHistoryLine(
            e.At, e.ActorUserId, ActionOf(e.Action), e.FromStage, e.ToStage!.Value, e.ArchiveReason, e.Text, e.MoveReason, e.BulkMoveId is { } bulk ? sizes[bulk] : null))];
    }

    private static ApplicationHistoryAction ActionOf(AuditAction action) => action switch
    {
        AuditAction.ApplicationMoved => ApplicationHistoryAction.Moved,
        AuditAction.ApplicationArchived => ApplicationHistoryAction.Archived,
        AuditAction.ApplicationRestored => ApplicationHistoryAction.Restored,
        _ => throw new InvalidOperationException($"{action} is not an application action."),
    };
}
