using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>The append-only record (S6): the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE. No personal data (S3).</summary>
internal sealed class CandidateChangeRecordConfiguration : IEntityTypeConfiguration<CandidateChangeRecord>
{
    public const string TableName = "candidate_change_records";

    public void Configure(EntityTypeBuilder<CandidateChangeRecord> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.OldConsentStatus).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.NewConsentStatus).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(r => new { r.TenantId, r.At });
        builder.HasIndex(r => r.CandidateId);
        builder.HasOne<Candidate>().WithMany().HasForeignKey(r => r.CandidateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
