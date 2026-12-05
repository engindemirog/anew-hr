using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The decision record (spec 0014, BR-10, S6): one row per suggestion (its key), append-only (trigger
/// <c>criteria_suggestion_decisions_append_only</c>), no text column. An acceptance names its criterion, a dismissal none.
/// </summary>
internal sealed class SuggestionDecisionConfiguration : IEntityTypeConfiguration<SuggestionDecision>
{
    public const string TableName = "criteria_suggestion_decisions";

    public void Configure(EntityTypeBuilder<SuggestionDecision> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_criteria_suggestion_decisions_kind", $"kind IN ({string.Join(',', Enum.GetNames<SuggestionDecisionKind>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint("ck_criteria_suggestion_decisions_criterion", "(kind = 'Dismissed') = (criterion_id IS NULL)");
        });
        builder.HasKey(d => d.SuggestionId);
        builder.Property(d => d.SuggestionId).ValueGeneratedNever();
        builder.Property(d => d.Kind).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(d => new { d.TenantId, d.DecidedAt });
        builder.HasIndex(d => d.CriterionId);
        builder.HasOne<CriterionSuggestion>().WithOne().HasForeignKey<SuggestionDecision>(d => d.SuggestionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Criterion>().WithMany().HasForeignKey(d => d.CriterionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
