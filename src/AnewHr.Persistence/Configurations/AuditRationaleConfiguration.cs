using AnewHr.Domain.Audit;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The rationales of audit log entries (spec 0011): one per entry, kept beside it, append-only like it (the
/// migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE; anonymization is backlog B-66).
/// </summary>
internal sealed class AuditRationaleConfiguration : IEntityTypeConfiguration<AuditRationale>
{
    public const string TableName = "audit_rationales";

    public void Configure(EntityTypeBuilder<AuditRationale> builder)
    {
        builder.ToTable(TableName, t => t.HasCheckConstraint(
            "ck_audit_rationales_rationale", $"char_length(btrim(rationale)) >= {AuditRationale.MinLength}"));
        builder.HasKey(r => r.AuditEntryId);
        builder.Property(r => r.AuditEntryId).ValueGeneratedNever();
        builder.Property(r => r.TenantId);
        builder.Property(r => r.Text).HasColumnName("rationale").HasMaxLength(AuditRationale.MaxLength).IsRequired();
        builder.HasOne<AuditLogEntry>().WithOne().HasForeignKey<AuditRationale>(r => r.AuditEntryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
