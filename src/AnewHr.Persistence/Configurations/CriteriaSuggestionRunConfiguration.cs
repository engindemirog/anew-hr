using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// One engine answer of criteria suggestions (spec 0014): append-only (the migration adds the trigger pattern named
/// <c>criteria_suggestion_runs_append_only</c>, which spec 0012's rights run detects). The model and the engine version
/// have spec 0013's fixed shapes, so no column can hold a prompt or an answer; <c>sequence</c> orders a position's answers.
/// </summary>
internal sealed class CriteriaSuggestionRunConfiguration : IEntityTypeConfiguration<CriteriaSuggestionRun>
{
    public const string TableName = "criteria_suggestion_runs";

    public void Configure(EntityTypeBuilder<CriteriaSuggestionRun> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_criteria_suggestion_runs_model", $"model ~ '{AuditEngineDetail.ModelShape}'");
            t.HasCheckConstraint("ck_criteria_suggestion_runs_engine_version", $"engine_version ~ '{AuditEngineDetail.EngineVersionShape}'");
            t.HasCheckConstraint("ck_criteria_suggestion_runs_set_aside_count", "set_aside_count >= 0");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Sequence).UseIdentityAlwaysColumn();
        builder.Property(r => r.Model).HasMaxLength(CriteriaSuggestionRun.ModelMaxLength).IsRequired();
        builder.Property(r => r.EngineVersion).HasMaxLength(CriteriaSuggestionRun.EngineVersionMaxLength).IsRequired();
        builder.HasIndex(r => r.Sequence).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.PositionId, r.Sequence });
        builder.HasMany(r => r.Suggestions).WithOne().HasForeignKey(s => s.RunId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(r => r.Suggestions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(r => r.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
