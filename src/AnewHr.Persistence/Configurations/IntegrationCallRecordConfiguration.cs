using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0023, AC-7 (S6): one row per answered integration call, append-only (triggers
/// <c>integration_call_records_append_only</c> and <c>_no_truncate</c>). No string column: no item, business id or key
/// text can be stored. The key's newest row is its <i>last used</i> time (index <c>(key_id, at DESC)</c>).
/// </summary>
internal sealed class IntegrationCallRecordConfiguration : IEntityTypeConfiguration<IntegrationCallRecord>
{
    public const string TableName = "integration_call_records";

    public const string LastUsedIndex = "ix_integration_call_records_key_id_at";

    public void Configure(EntityTypeBuilder<IntegrationCallRecord> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_integration_call_records_list", $"list IN ({string.Join(',', Enum.GetNames<IntegrationList>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint("ck_integration_call_records_position", "(list = 'Applications') = (position_id IS NOT NULL)");
            t.HasCheckConstraint("ck_integration_call_records_items", $"items BETWEEN 0 AND {IntegrationCallRecord.MaxItems}");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        // Get-only members are mapped explicitly (Known traps, specs 0009 and 0015).
        builder.Property(r => r.TenantId).IsRequired();
        builder.Property(r => r.KeyId).IsRequired();
        builder.Property(r => r.At).IsRequired();
        builder.Property(r => r.List).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(r => r.PositionId);
        builder.Property(r => r.Items).IsRequired();
        builder.HasIndex(r => new { r.KeyId, r.At }).IsDescending(false, true).HasDatabaseName(LastUsedIndex);
        builder.HasIndex(r => new { r.TenantId, r.At });
        builder.HasOne<IntegrationKey>().WithMany().HasForeignKey(r => r.KeyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(r => r.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
