using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Spec 0023: an organization's integration keys. The public identifier and a 32-byte hash only — no column can hold
/// the key text (AC-1). The database checks what the domain checks: at least one permission, a name of 1–100 code
/// points, expiry after creation, and the revocation's time and actor together.
/// </summary>
internal sealed class IntegrationKeyConfiguration : IEntityTypeConfiguration<IntegrationKey>
{
    public const string TableName = "integration_keys";

    public const string PublicIdIndex = "ux_integration_keys_public_id";

    public void Configure(EntityTypeBuilder<IntegrationKey> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_integration_keys_permission", "read_positions OR read_applications");
            t.HasCheckConstraint("ck_integration_keys_name", $"char_length(name) BETWEEN 1 AND {IntegrationKey.NameMaxLength}");
            t.HasCheckConstraint("ck_integration_keys_public_id", $"char_length(public_id) = {IntegrationKey.PublicIdLength}");
            t.HasCheckConstraint("ck_integration_keys_secret_hash", $"octet_length(secret_hash) = {IntegrationKey.SecretHashLength}");
            t.HasCheckConstraint("ck_integration_keys_expiry", "expires_at > created_at");
            t.HasCheckConstraint("ck_integration_keys_revoked", "(revoked_at IS NULL) = (revoked_by_user_id IS NULL)");
        });
        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).ValueGeneratedNever();
        builder.Property(k => k.PublicId).HasMaxLength(IntegrationKey.PublicIdLength).IsRequired();
        builder.Property(k => k.SecretHash).IsRequired();
        builder.Property(k => k.Name).HasMaxLength(IntegrationKey.NameMaxLength).IsRequired();
        builder.Property(k => k.ReadPositions).IsRequired();
        builder.Property(k => k.ReadApplications).IsRequired();
        builder.Property(k => k.CreatedAt).IsRequired();
        builder.Property(k => k.CreatedByUserId).IsRequired();
        builder.Property(k => k.ExpiresAt).IsRequired();
        builder.Property(k => k.RevokedAt);
        builder.Property(k => k.RevokedByUserId);

        // The directory finds a key by its public identifier before any organization is known: unique installation-wide.
        builder.HasIndex(k => k.PublicId).IsUnique().HasDatabaseName(PublicIdIndex);
        builder.HasIndex(k => new { k.TenantId, k.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(k => k.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(k => k.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(k => k.RevokedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
