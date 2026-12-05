using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>The append-only record (S6): the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE. Ids and the stage only.</summary>
internal sealed class ApplicationChangeRecordConfiguration : IEntityTypeConfiguration<ApplicationChangeRecord>
{
    public const string TableName = "application_change_records";

    public void Configure(EntityTypeBuilder<ApplicationChangeRecord> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.NewStage).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(r => new { r.TenantId, r.At });
        builder.HasIndex(r => r.ApplicationId);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(r => r.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Candidate>().WithMany().HasForeignKey(r => r.CandidateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(r => r.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
