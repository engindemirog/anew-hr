using AnewHr.Domain.Common;

namespace AnewHr.Domain.Audit;

/// <summary>
/// What an export entry of the audit log records beside the entry (spec 0021, Clarify, Recorded; AC-5): how many rows
/// the file held and how many applications were left out because their candidate's retention period had ended.
/// Append-only like the entry (the database refuses UPDATE, DELETE and TRUNCATE). It holds <b>two numbers and no
/// text</b>: no candidate, no title, no file name. Both come from one board read of at most 500 applications.
/// </summary>
public sealed class AuditExportDetail : ITenantOwned
{
    /// <summary>The most applications one export reads: the board's limit (spec 0011, Limits; B-69).</summary>
    public const int MaxRows = 500;

    private AuditExportDetail()
    {
    }

    public AuditExportDetail(AuditLogEntry entry, int rowsWritten, int rowsLeftOut)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.Action.IsExport())
        {
            throw new ArgumentException("Only an export entry has export details.", nameof(entry));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(rowsWritten);
        ArgumentOutOfRangeException.ThrowIfNegative(rowsLeftOut);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowsWritten + rowsLeftOut, MaxRows, nameof(rowsLeftOut));
        AuditEntryId = entry.Id;
        TenantId = entry.TenantId;
        RowsWritten = (short)rowsWritten;
        RowsLeftOut = (short)rowsLeftOut;
    }

    public Guid AuditEntryId { get; }

    public Guid TenantId { get; }

    /// <summary>The application rows the file held (0–500), the heading row not counted.</summary>
    public short RowsWritten { get; }

    /// <summary>The applications left out because their candidate's retention end had passed (spec 0021, AC-4).</summary>
    public short RowsLeftOut { get; }
}
