using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The append-only record (S6): the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE. Ids and the stage only.
/// Spec 0022: a creation by import names its audit entry (<c>import_entry_id</c>), on a creation only.
/// </summary>
internal sealed class ApplicationChangeRecordConfiguration : IEntityTypeConfiguration<ApplicationChangeRecord>
{
    public const string TableName = "application_change_records";

    public void Configure(EntityTypeBuilder<ApplicationChangeRecord> builder)
    {
        // Spec 0022: only a creation names the import that made it.
        builder.ToTable(TableName, t => t.HasCheckConstraint("ck_application_change_records_import_entry", "import_entry_id IS NULL OR kind = 'Created'"));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.ImportEntryId);
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.NewStage).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(r => new { r.TenantId, r.At });
        builder.HasIndex(r => r.ApplicationId);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(r => r.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Candidate>().WithMany().HasForeignKey(r => r.CandidateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(r => r.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AuditLogEntry>().WithMany().HasForeignKey(r => r.ImportEntryId).OnDelete(DeleteBehavior.Restrict);
    }
}
