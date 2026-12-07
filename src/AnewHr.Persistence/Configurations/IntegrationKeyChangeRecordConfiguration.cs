using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0023, AC-2 (S6): the record of key changes, append-only (triggers <c>integration_key_change_records_append_only</c>
/// and <c>_no_truncate</c>, so the application identity may only read and add, spec 0012). No string column.
/// </summary>
internal sealed class IntegrationKeyChangeRecordConfiguration : IEntityTypeConfiguration<IntegrationKeyChangeRecord>
{
    public const string TableName = "integration_key_change_records";

    public void Configure(EntityTypeBuilder<IntegrationKeyChangeRecord> builder)
    {
        builder.ToTable(TableName, t =>
            t.HasCheckConstraint("ck_integration_key_change_records_kind", $"kind IN ({string.Join(',', Enum.GetNames<IntegrationKeyChangeKind>().Select(n => $"'{n}'"))})"));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        // Get-only members are mapped explicitly (Known traps, specs 0009 and 0015).
        builder.Property(r => r.TenantId).IsRequired();
        builder.Property(r => r.ActorUserId).IsRequired();
        builder.Property(r => r.KeyId).IsRequired();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(r => r.At).IsRequired();
        builder.HasIndex(r => new { r.TenantId, r.At });
        builder.HasIndex(r => r.KeyId);
        builder.HasOne<IntegrationKey>().WithMany().HasForeignKey(r => r.KeyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
