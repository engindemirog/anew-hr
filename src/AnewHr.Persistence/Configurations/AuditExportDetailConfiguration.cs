using AnewHr.Domain.Audit;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The counts of an export entry of the audit log (spec 0021, AC-5): one per export entry, kept beside it, append-only
/// like it (the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE, named
/// <c>audit_export_details_append_only</c> so spec 0012's least-privilege role finds it). Two checked numbers, no text.
/// </summary>
internal sealed class AuditExportDetailConfiguration : IEntityTypeConfiguration<AuditExportDetail>
{
    public const string TableName = "audit_export_details";

    public void Configure(EntityTypeBuilder<AuditExportDetail> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_audit_export_details_rows_written", $"rows_written BETWEEN 0 AND {AuditExportDetail.MaxRows}");
            t.HasCheckConstraint("ck_audit_export_details_rows_left_out", $"rows_left_out BETWEEN 0 AND {AuditExportDetail.MaxRows}");
            t.HasCheckConstraint("ck_audit_export_details_rows", $"rows_written + rows_left_out <= {AuditExportDetail.MaxRows}");
        });
        builder.HasKey(d => d.AuditEntryId);
        builder.Property(d => d.AuditEntryId).ValueGeneratedNever();

        // Get-only properties are mapped only when named (Known traps, spec 0009, BUILD step 3).
        builder.Property(d => d.TenantId);
        builder.Property(d => d.RowsWritten);
        builder.Property(d => d.RowsLeftOut);
        builder.HasOne<AuditLogEntry>().WithOne().HasForeignKey<AuditExportDetail>(d => d.AuditEntryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
