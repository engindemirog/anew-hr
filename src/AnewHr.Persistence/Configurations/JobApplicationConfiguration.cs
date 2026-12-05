using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Applications (spec 0010): one per candidate and position, the unique index deciding between two identical
/// adds (AC-6). Candidates and positions are never deleted, so nothing cascades. Spec 0011 adds the time the
/// application entered its stage, its archive time and reason (set together or not at all), and the row version.
/// </summary>
internal sealed class JobApplicationConfiguration : IEntityTypeConfiguration<JobApplication>
{
    public const string TableName = "applications";

    public const string OnePerPositionIndex = "ux_applications_tenant_id_candidate_id_position_id";

    /// <summary>
    /// PostgreSQL's row version (<c>xmin</c>) as the concurrency token: a decision based on an older one updates no
    /// row and is refused as "changed meanwhile" (spec 0011, AC-5).
    /// </summary>
    public const string Version = "Version";

    public void Configure(EntityTypeBuilder<JobApplication> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_applications_stage", "stage IN ('Screening','Interview','Offer','Outcome')");
            t.HasCheckConstraint("ck_applications_archive_reason", $"archive_reason IN ({ArchiveReasons})");
            t.HasCheckConstraint("ck_applications_archived", "(archived_at IS NULL) = (archive_reason IS NULL)");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Stage).HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.Masked).HasDefaultValue(true);
        builder.Property(a => a.StageChangedAt);
        builder.Property(a => a.ArchivedAt);
        builder.Property(a => a.ArchiveReason).HasConversion<string>().HasMaxLength(32);
        builder.Property<uint>(Version).IsRowVersion();
        builder.Ignore(a => a.IsArchived);
        builder.Ignore(a => a.InStageSince);
        builder.HasIndex(a => new { a.TenantId, a.CandidateId, a.PositionId }).IsUnique().HasDatabaseName(OnePerPositionIndex);
        builder.HasIndex(a => new { a.TenantId, a.PositionId, a.AppliedAt });
        builder.HasOne<Candidate>().WithMany().HasForeignKey(a => a.CandidateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(a => a.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>The six archive reasons as an SQL list, for the checks of applications and audit entries.</summary>
    internal static string ArchiveReasons => string.Join(',', Enum.GetNames<ArchiveReason>().Select(n => $"'{n}'"));

    /// <summary>The four stages as an SQL list.</summary>
    internal static string Stages => string.Join(',', Enum.GetNames<ApplicationStage>().Select(n => $"'{n}'"));
}
