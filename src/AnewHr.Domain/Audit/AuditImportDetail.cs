using AnewHr.Domain.Common;

namespace AnewHr.Domain.Audit;

/// <summary>
/// What an import entry of the audit log records beside the entry (spec 0022, Clarify, Recorded; AC-7): how many
/// candidates the import created, each with an application on the entry's position. Append-only like the entry (the
/// database refuses UPDATE, DELETE and TRUNCATE). It holds <b>one number and no text</b>: no file name, no value of the
/// file, no candidate. A refused import writes no entry and so no detail: the count is 1–500.
/// </summary>
public sealed class AuditImportDetail : ITenantOwned
{
    /// <summary>The most candidates one import creates: the board's limit (spec 0022, Clarify, Limits; B-69).</summary>
    public const int MaxCandidates = 500;

    private AuditImportDetail()
    {
    }

    public AuditImportDetail(AuditLogEntry entry, int candidatesCreated)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.Action.IsImport())
        {
            throw new ArgumentException("Only an import entry has import details.", nameof(entry));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(candidatesCreated, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(candidatesCreated, MaxCandidates);
        AuditEntryId = entry.Id;
        TenantId = entry.TenantId;
        CandidatesCreated = (short)candidatesCreated;
    }

    public Guid AuditEntryId { get; }

    public Guid TenantId { get; }

    /// <summary>The candidates the import created (1–500), each with one application.</summary>
    public short CandidatesCreated { get; }
}
