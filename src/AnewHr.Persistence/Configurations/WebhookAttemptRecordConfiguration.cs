using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0024, AC-7 (S6): one record per delivery attempt, append-only (triggers <c>webhook_attempt_records_append_only</c>
/// and <c>_no_truncate</c>). No string column; indexed by endpoint and time for the minute budget.
/// </summary>
internal sealed class WebhookAttemptRecordConfiguration : IEntityTypeConfiguration<WebhookAttemptRecord>
{
    public const string TableName = "webhook_attempt_records";

    public void Configure(EntityTypeBuilder<WebhookAttemptRecord> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_webhook_attempt_records_outcome", $"outcome IN ({string.Join(',', Enum.GetNames<WebhookOutcome>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint("ck_webhook_attempt_records_duration", "duration_ms >= 0");
            t.HasCheckConstraint("ck_webhook_attempt_records_status_code", "status_code IS NULL OR status_code BETWEEN 100 AND 999");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        // Get-only members are mapped explicitly (Known traps, specs 0009 and 0015).
        builder.Property(r => r.TenantId).IsRequired();
        builder.Property(r => r.DeliveryId).IsRequired();
        builder.Property(r => r.EndpointId).IsRequired();
        builder.Property(r => r.At).IsRequired();
        builder.Property(r => r.Outcome).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(r => r.StatusCode);
        builder.Property(r => r.DurationMs).IsRequired();
        builder.HasIndex(r => new { r.EndpointId, r.At }).IsDescending(false, true);
        builder.HasIndex(r => r.DeliveryId);
        builder.HasOne<WebhookDelivery>().WithMany().HasForeignKey(r => r.DeliveryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebhookEndpoint>().WithMany().HasForeignKey(r => r.EndpointId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
