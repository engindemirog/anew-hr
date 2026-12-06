using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// A position's criteria (spec 0009). No unique index on the text: PostgreSQL's <c>lower()</c> folds by
/// collation and would disagree with the domain's ordinal check (plan 0009, Risks). Removed rows stay.
/// </summary>
internal sealed class CriterionConfiguration : IEntityTypeConfiguration<Criterion>
{
    public const string TableName = "criteria";

    public void Configure(EntityTypeBuilder<Criterion> builder)
    {
        builder.ToTable(TableName, t => t.HasCheckConstraint("ck_criteria_type", "type IN ('Required','Preferred')"));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Text).HasMaxLength(Criterion.TextMaxLength).IsRequired();
        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(16);
        builder.Property(c => c.VerifiabilityNote).HasMaxLength(Criterion.VerifiabilityNoteMaxLength).IsRequired();
        builder.Ignore(c => c.IsRemoved);
        builder.Ignore(c => c.FromSuggestion);

        // Spec 0014: the suggestion a criterion was accepted from; at most one criterion per suggestion.
        builder.Property(c => c.SuggestionId);
        builder.HasIndex(c => c.SuggestionId).IsUnique().HasFilter("suggestion_id IS NOT NULL");
        builder.HasOne<CriterionSuggestion>().WithMany().HasForeignKey(c => c.SuggestionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.TenantId, c.PositionId, c.SortOrder }).HasFilter("removed_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
