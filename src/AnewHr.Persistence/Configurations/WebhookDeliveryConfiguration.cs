using AnewHr.Domain.Integrations;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0024, AC-5: the delivery queue — an ordinary table (it is worked, not recorded). One delivery per event and
/// endpoint; due pending deliveries are found by a partial index; attempts 0–6; a lease's time and token together.
/// </summary>
internal sealed class WebhookDeliveryConfiguration : IEntityTypeConfiguration<WebhookDelivery>
{
    public const string TableName = "webhook_deliveries";

    public const string DueIndex = "ix_webhook_deliveries_due";

    public void Configure(EntityTypeBuilder<WebhookDelivery> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_webhook_deliveries_status", $"status IN ({string.Join(',', Enum.GetNames<WebhookDeliveryStatus>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint("ck_webhook_deliveries_attempts", $"attempts BETWEEN 0 AND {WebhookRetrySchedule.MaxAttempts}");
            t.HasCheckConstraint("ck_webhook_deliveries_lease", "(lease_until IS NULL) = (lease_token IS NULL)");
            t.HasCheckConstraint("ck_webhook_deliveries_outcome", $"last_outcome IS NULL OR last_outcome IN ({string.Join(',', Enum.GetNames<WebhookOutcome>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint("ck_webhook_deliveries_last_attempt", "(last_outcome IS NULL) = (last_attempt_at IS NULL)");
        });
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.TenantId).IsRequired();
        builder.Property(d => d.EventId).IsRequired();
        builder.Property(d => d.EndpointId).IsRequired();
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(d => d.Attempts).IsRequired();
        builder.Property(d => d.CreatedAt).IsRequired();
        builder.Property(d => d.NextAttemptAt).IsRequired();
        builder.Property(d => d.LeaseUntil);
        builder.Property(d => d.LeaseToken);
        builder.Property(d => d.LastOutcome).HasConversion<string>().HasMaxLength(32);
        builder.Property(d => d.LastStatusCode);
        builder.Property(d => d.LastAttemptAt);
        builder.HasIndex(d => new { d.EventId, d.EndpointId }).IsUnique();
        builder.HasIndex(d => d.NextAttemptAt).HasFilter("status = 'Pending'").HasDatabaseName(DueIndex);
        builder.HasIndex(d => new { d.EndpointId, d.CreatedAt }).IsDescending(false, true);
        builder.HasOne<WebhookEvent>().WithMany().HasForeignKey(d => d.EventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebhookEndpoint>().WithMany().HasForeignKey(d => d.EndpointId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
