using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Applications (spec 0010): one per candidate and position, the unique index deciding between two identical
/// adds (AC-6). Candidates and positions are never deleted, so nothing cascades. No archive reason yet (B-61).
/// </summary>
internal sealed class JobApplicationConfiguration : IEntityTypeConfiguration<JobApplication>
{
    public const string TableName = "applications";

    public const string OnePerPositionIndex = "ux_applications_tenant_id_candidate_id_position_id";

    public void Configure(EntityTypeBuilder<JobApplication> builder)
    {
        builder.ToTable(TableName, t => t.HasCheckConstraint("ck_applications_stage", "stage IN ('Screening','Interview','Offer','Outcome')"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Stage).HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.Masked).HasDefaultValue(true);
        builder.HasIndex(a => new { a.TenantId, a.CandidateId, a.PositionId }).IsUnique().HasDatabaseName(OnePerPositionIndex);
        builder.HasIndex(a => new { a.TenantId, a.PositionId, a.AppliedAt });
        builder.HasOne<Candidate>().WithMany().HasForeignKey(a => a.CandidateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(a => a.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
