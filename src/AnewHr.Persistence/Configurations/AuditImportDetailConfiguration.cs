using AnewHr.Domain.Audit;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The count of an import entry of the audit log (spec 0022, AC-7): one per import entry, kept beside it, append-only
/// like it (the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE, named
/// <c>audit_import_details_append_only</c> so spec 0012's least-privilege role finds it). One checked number, no text.
/// </summary>
internal sealed class AuditImportDetailConfiguration : IEntityTypeConfiguration<AuditImportDetail>
{
    public const string TableName = "audit_import_details";

    public void Configure(EntityTypeBuilder<AuditImportDetail> builder)
    {
        builder.ToTable(TableName, t =>
            t.HasCheckConstraint("ck_audit_import_details_candidates_created", $"candidates_created BETWEEN 1 AND {AuditImportDetail.MaxCandidates}"));
        builder.HasKey(d => d.AuditEntryId);
        builder.Property(d => d.AuditEntryId).ValueGeneratedNever();

        // Get-only properties are mapped only when named (Known traps, spec 0009, BUILD step 3).
        builder.Property(d => d.TenantId);
        builder.Property(d => d.CandidatesCreated);
        builder.HasOne<AuditLogEntry>().WithOne().HasForeignKey<AuditImportDetail>(d => d.AuditEntryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
