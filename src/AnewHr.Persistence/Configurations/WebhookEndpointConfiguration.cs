using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0024: an organization's webhook endpoints. The database checks what the domain checks: at least one event, a name
/// of 1–100 code points, an address of at most 2048, a known status, the sealed secret present exactly while the endpoint
/// is not deleted (deleting destroys it), and a status change's time and actor together. A name is unique among the
/// organization's endpoints that are not deleted, case ignored (<c>ux_webhook_endpoints_active_name</c>, created in the
/// migration on <c>lower(name)</c>).
/// </summary>
internal sealed class WebhookEndpointConfiguration : IEntityTypeConfiguration<WebhookEndpoint>
{
    public const string TableName = "webhook_endpoints";

    public void Configure(EntityTypeBuilder<WebhookEndpoint> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_webhook_endpoints_events", "sends_application_created OR sends_stage_changed");
            t.HasCheckConstraint("ck_webhook_endpoints_name", $"char_length(name) BETWEEN 1 AND {WebhookEndpoint.NameMaxLength}");
            t.HasCheckConstraint("ck_webhook_endpoints_url", $"char_length(url) BETWEEN 1 AND {WebhookEndpoint.UrlMaxLength}");
            t.HasCheckConstraint("ck_webhook_endpoints_status", $"status IN ({string.Join(',', Enum.GetNames<WebhookEndpointStatus>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint("ck_webhook_endpoints_secret", "(sealed_secret IS NULL) = (status = 'Deleted')");
            t.HasCheckConstraint("ck_webhook_endpoints_status_changed", "(status_changed_at IS NULL) = (status_changed_by_user_id IS NULL)");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.TenantId).IsRequired();
        builder.Property(e => e.Name).HasMaxLength(WebhookEndpoint.NameMaxLength).IsRequired();
        builder.Property(e => e.Url).HasMaxLength(WebhookEndpoint.UrlMaxLength).IsRequired();
        builder.Property(e => e.SendsApplicationCreated).IsRequired();
        builder.Property(e => e.SendsStageChanged).IsRequired();
        builder.Property(e => e.SealedSecret).HasMaxLength(256);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(e => e.CreatedByUserId).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.StatusChangedAt);
        builder.Property(e => e.StatusChangedByUserId);
        builder.HasIndex(e => new { e.TenantId, e.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.StatusChangedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
