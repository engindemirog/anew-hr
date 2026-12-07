using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0024, AC-7 (S6): the record of endpoint changes, append-only (triggers <c>webhook_endpoint_change_records_append_only</c>
/// and <c>_no_truncate</c>, so the application identity may only read and add, spec 0012). No string column.
/// </summary>
internal sealed class WebhookEndpointChangeRecordConfiguration : IEntityTypeConfiguration<WebhookEndpointChangeRecord>
{
    public const string TableName = "webhook_endpoint_change_records";

    public void Configure(EntityTypeBuilder<WebhookEndpointChangeRecord> builder)
    {
        builder.ToTable(TableName, t =>
            t.HasCheckConstraint("ck_webhook_endpoint_change_records_kind", $"kind IN ({string.Join(',', Enum.GetNames<WebhookEndpointChangeKind>().Select(n => $"'{n}'"))})"));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        // Get-only members are mapped explicitly (Known traps, specs 0009 and 0015).
        builder.Property(r => r.TenantId).IsRequired();
        builder.Property(r => r.ActorUserId).IsRequired();
        builder.Property(r => r.EndpointId).IsRequired();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(r => r.At).IsRequired();
        builder.HasIndex(r => new { r.TenantId, r.At });
        builder.HasIndex(r => r.EndpointId);
        builder.HasOne<WebhookEndpoint>().WithMany().HasForeignKey(r => r.EndpointId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
