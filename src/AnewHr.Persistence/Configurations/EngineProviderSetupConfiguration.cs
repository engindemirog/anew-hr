using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// An organization's engine provider set-up (spec 0013): one row per organization, keyed by it. The key only encrypted
/// (<c>protected_key</c>, <c>k1.</c> + base64) and its last four characters. An ordinary table: removing the set-up
/// deletes the row, so the stored key is gone, not flagged. The model's shape is checked here, the catalogue in code
/// (a new model needs no migration).
/// </summary>
internal sealed class EngineProviderSetupConfiguration : IEntityTypeConfiguration<EngineProviderSetup>
{
    public const string TableName = "engine_provider_setups";

    /// <summary>PostgreSQL's row version (<c>xmin</c>): a change based on an older one updates no row (Requirement 2).</summary>
    public const string Version = "Version";

    public static string Providers => string.Join(',', Enum.GetNames<EngineProvider>().Select(n => $"'{n}'"));

    public static string TestOutcomes => string.Join(',', Enum.GetNames<ConnectionTestOutcome>().Select(n => $"'{n}'"));

    public void Configure(EntityTypeBuilder<EngineProviderSetup> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_engine_provider_setups_provider", $"provider IN ({Providers})");
            t.HasCheckConstraint("ck_engine_provider_setups_model", $"model ~ '{AuditEngineDetail.ModelShape}'");
            t.HasCheckConstraint("ck_engine_provider_setups_protected_key", "protected_key ~ '^k1\\.[A-Za-z0-9+/]+=*$'");
            t.HasCheckConstraint("ck_engine_provider_setups_key_last_four", "char_length(key_last_four) BETWEEN 1 AND 4");
            t.HasCheckConstraint("ck_engine_provider_setups_last_test_outcome", $"last_test_outcome IN ({TestOutcomes})");
            t.HasCheckConstraint("ck_engine_provider_setups_last_test", "(last_test_outcome IS NULL) = (last_tested_at IS NULL)");
        });
        builder.HasKey(s => s.TenantId);
        builder.Property(s => s.TenantId).ValueGeneratedNever();
        builder.Property(s => s.Provider).HasConversion<string>().HasMaxLength(32);
        builder.Property(s => s.Model).HasMaxLength(EngineModelCatalogue.ModelMaxLength).IsRequired();
        builder.Property(s => s.ProtectedKey).IsRequired();
        builder.Property(s => s.KeyLastFour).HasMaxLength(ProviderKeyRules.ShownLength).IsRequired();
        builder.Property(s => s.LastTestOutcome).HasConversion<string>().HasMaxLength(32);
        builder.Property(s => s.LastTestedAt);
        builder.Property(s => s.UpdatedAt);
        builder.Property(s => s.UpdatedByUserId);
        builder.Property<uint>(Version).IsRowVersion();
        builder.HasOne<Tenant>().WithOne().HasForeignKey<EngineProviderSetup>(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
