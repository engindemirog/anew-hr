using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The suggestions an answer kept (spec 0014), exactly as the engine wrote them: append-only (trigger
/// <c>criteria_suggestions_append_only</c>), one place per answer from 1 to 30, the same lengths a criterion has.
/// </summary>
internal sealed class CriterionSuggestionConfiguration : IEntityTypeConfiguration<CriterionSuggestion>
{
    public const string TableName = "criteria_suggestions";

    public void Configure(EntityTypeBuilder<CriterionSuggestion> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_criteria_suggestions_type", "type IN ('Required','Preferred')");
            t.HasCheckConstraint("ck_criteria_suggestions_place", $"place BETWEEN 1 AND {CriteriaSuggestionRun.MaxKept}");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Place).HasColumnType("smallint");
        builder.Property(s => s.Text).HasMaxLength(Criterion.TextMaxLength).IsRequired();
        builder.Property(s => s.Type).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.VerifiabilityNote).HasMaxLength(Criterion.VerifiabilityNoteMaxLength).IsRequired();
        builder.Property(s => s.PostingPassage).HasMaxLength(PostingPassage.MaxLength).IsRequired();
        builder.HasIndex(s => new { s.RunId, s.Place }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
