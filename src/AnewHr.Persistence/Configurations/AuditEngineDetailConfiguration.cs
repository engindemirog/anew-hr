using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The engine details of an audit log entry (spec 0013, AC-8): one per engine entry, kept beside it, append-only like
/// it (the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE, named <c>audit_engine_details_append_only</c>
/// so spec 0012's least-privilege role finds it). Every column is checked; no column can hold a prompt, an answer or a
/// key: the model and the engine version have a fixed shape, everything else is a name from a list or a number.
/// </summary>
internal sealed class AuditEngineDetailConfiguration : IEntityTypeConfiguration<AuditEngineDetail>
{
    public const string TableName = "audit_engine_details";

    public void Configure(EntityTypeBuilder<AuditEngineDetail> builder)
    {
        static string Names<T>()
            where T : struct, Enum => string.Join(',', Enum.GetNames<T>().Select(n => $"'{n}'"));

        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_audit_engine_details_provider", $"provider IN ({Names<EngineProvider>()})");
            t.HasCheckConstraint("ck_audit_engine_details_model", $"model ~ '{AuditEngineDetail.ModelShape}'");
            t.HasCheckConstraint("ck_audit_engine_details_provider_model", "(provider IS NULL) = (model IS NULL)");
            t.HasCheckConstraint("ck_audit_engine_details_purpose", $"purpose IN ({Names<EnginePurpose>()})");
            t.HasCheckConstraint("ck_audit_engine_details_engine_version", $"engine_version ~ '{AuditEngineDetail.EngineVersionShape}'");
            t.HasCheckConstraint("ck_audit_engine_details_outcome", $"outcome IN ({Names<EngineOutcome>()})");
            t.HasCheckConstraint("ck_audit_engine_details_attempts", "attempts BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_audit_engine_details_duration_ms", "duration_ms >= 0");
            t.HasCheckConstraint(
                "ck_audit_engine_details_call",
                "(purpose IS NULL AND engine_version IS NULL AND outcome IS NULL AND attempts IS NULL AND duration_ms IS NULL AND provider IS NOT NULL)" +
                " OR (purpose IS NOT NULL AND engine_version IS NOT NULL AND outcome IS NOT NULL AND attempts IS NOT NULL AND duration_ms IS NOT NULL" +
                " AND (provider IS NULL) = (outcome = 'NotConfigured'))");
        });
        builder.HasKey(d => d.AuditEntryId);
        builder.Property(d => d.AuditEntryId).ValueGeneratedNever();

        // Get-only properties are mapped only when named (Known traps, spec 0009, BUILD step 3).
        builder.Property(d => d.TenantId);
        builder.Property(d => d.Provider).HasConversion<string>().HasMaxLength(32);
        builder.Property(d => d.Model).HasMaxLength(EngineModelCatalogue.ModelMaxLength);
        builder.Property(d => d.Purpose).HasConversion<string>().HasMaxLength(32);
        builder.Property(d => d.EngineVersion).HasMaxLength(AuditEngineDetail.EngineVersionMaxLength);
        builder.Property(d => d.Outcome).HasConversion<string>().HasMaxLength(32);
        builder.Property(d => d.Attempts);
        builder.Property(d => d.DurationMs);
        builder.HasOne<AuditLogEntry>().WithOne().HasForeignKey<AuditEngineDetail>(d => d.AuditEntryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
