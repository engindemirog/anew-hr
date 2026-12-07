using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0024, AC-3, AC-4, AC-7 (S2, S6): queued events, append-only (triggers <c>webhook_events_append_only</c> and
/// <c>_no_truncate</c>). Business ids as text, no key to candidates or positions (plan A-6); per type, the stage columns
/// it carries and no other.
/// </summary>
internal sealed class WebhookEventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public const string TableName = "webhook_events";

    public void Configure(EntityTypeBuilder<WebhookEvent> builder)
    {
        string stages = string.Join(',', Enum.GetNames<ApplicationStage>().Select(n => $"'{n}'"));
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_webhook_events_type", $"type IN ({string.Join(',', Enum.GetNames<WebhookEventType>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint(
                "ck_webhook_events_stages",
                "(type = 'ApplicationCreated' AND stage IS NOT NULL AND from_stage IS NULL AND to_stage IS NULL)"
                + " OR (type = 'ApplicationStageChanged' AND stage IS NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL AND from_stage <> to_stage)");
            t.HasCheckConstraint("ck_webhook_events_stage_codes", $"(stage IS NULL OR stage IN ({stages})) AND (from_stage IS NULL OR from_stage IN ({stages})) AND (to_stage IS NULL OR to_stage IN ({stages}))");
            t.HasCheckConstraint("ck_webhook_events_business_ids", $"char_length(position_business_id) BETWEEN 1 AND {WebhookEvent.BusinessIdMaxLength} AND char_length(candidate_business_id) BETWEEN 1 AND {WebhookEvent.BusinessIdMaxLength}");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        // Get-only members are mapped explicitly (Known traps, specs 0009 and 0015).
        builder.Property(e => e.TenantId).IsRequired();
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.OccurredAt).IsRequired();
        builder.Property(e => e.PositionBusinessId).HasMaxLength(WebhookEvent.BusinessIdMaxLength).IsRequired();
        builder.Property(e => e.CandidateBusinessId).HasMaxLength(WebhookEvent.BusinessIdMaxLength).IsRequired();
        builder.Property(e => e.Stage).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.FromStage).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.ToStage).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(e => new { e.TenantId, e.OccurredAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
