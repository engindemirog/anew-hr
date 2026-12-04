using AnewHr.Domain.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

internal sealed class TranslationConfiguration : IEntityTypeConfiguration<Translation>
{
    public void Configure(EntityTypeBuilder<Translation> builder)
    {
        builder.ToTable("translations");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.LanguageTag).HasMaxLength(LanguageTag.MaxLength).IsRequired();
        builder.Property(t => t.Key).HasMaxLength(Translation.KeyMaxLength).IsRequired();
        builder.Property(t => t.Text).HasMaxLength(Translation.TextMaxLength).IsRequired();
        builder.HasIndex(t => new { t.TenantId, t.LanguageTag, t.Key }).IsUnique();

        // A translation belongs to a language of its own organization: the key carries the tenant.
        builder.HasOne<Language>().WithMany()
            .HasForeignKey(t => new { t.TenantId, t.LanguageTag })
            .HasPrincipalKey(l => new { l.TenantId, l.Tag })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
