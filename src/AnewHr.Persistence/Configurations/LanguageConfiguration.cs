using AnewHr.Domain.Localization;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

internal sealed class LanguageConfiguration : IEntityTypeConfiguration<Language>
{
    /// <summary>At most one default that is not removed per organization (spec 0006, AC-6): the second line of defence.</summary>
    public const string OneDefaultIndex = "ux_languages_one_default";

    public void Configure(EntityTypeBuilder<Language> builder)
    {
        builder.ToTable("languages");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Tag).HasMaxLength(LanguageTag.MaxLength).IsRequired();
        builder.Property(l => l.Name).HasMaxLength(Language.NameMaxLength).IsRequired();
        builder.HasAlternateKey(l => new { l.TenantId, l.Tag }); // one row per tag; tags are stored normalized, so any case collides
        builder.HasIndex(l => l.TenantId).IsUnique().HasFilter("is_default AND removed_at IS NULL").HasDatabaseName(OneDefaultIndex);
        builder.Ignore(l => l.IsActive);
        builder.Ignore(l => l.CanBeRemoved);
        builder.Ignore(l => l.Version);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
