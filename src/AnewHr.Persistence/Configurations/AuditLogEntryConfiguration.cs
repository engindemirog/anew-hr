using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The organization's audit log (spec 0011, BR-08, S6): append-only, the migration adds a trigger that refuses
/// UPDATE, DELETE and TRUNCATE. <c>sequence</c> is an identity column, the order of writing (AC-8). Ids, the
/// candidate's business id, stages and the archive reason only: no free text, no personal data. Since spec 0013 an
/// entry may be about no application (an engine call or a set-up change): the application's columns are then all
/// empty, and all set for a decision (<c>ck_audit_log_entries_subject</c>).
/// </summary>
internal sealed class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public const string TableName = "audit_log_entries";

    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        string actions = string.Join(',', Enum.GetNames<AuditAction>().Select(n => $"'{n}'"));
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_audit_log_entries_action", $"action IN ({actions})");
            t.HasCheckConstraint("ck_audit_log_entries_from_stage", $"from_stage IN ({JobApplicationConfiguration.Stages})");
            t.HasCheckConstraint("ck_audit_log_entries_to_stage", $"to_stage IN ({JobApplicationConfiguration.Stages})");
            t.HasCheckConstraint("ck_audit_log_entries_archive_reason", $"archive_reason IN ({JobApplicationConfiguration.ArchiveReasons})");
            t.HasCheckConstraint("ck_audit_log_entries_archived", "(action = 'ApplicationArchived') = (archive_reason IS NOT NULL)");
            t.HasCheckConstraint("ck_audit_log_entries_candidate_business_id", "candidate_business_id ~ '^A-[0-9]{4,10}$'");
            string decisions = string.Join(',', Enum.GetValues<AuditAction>().Where(a => a.IsApplicationDecision()).Select(a => $"'{a}'"));
            t.HasCheckConstraint(
                "ck_audit_log_entries_subject",
                $"CASE WHEN action IN ({decisions})" +
                " THEN application_id IS NOT NULL AND candidate_id IS NOT NULL AND candidate_business_id IS NOT NULL AND position_id IS NOT NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL" +
                " ELSE application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL END");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Sequence).UseIdentityAlwaysColumn();

        // Get-only properties are mapped only when named (Known traps, spec 0009, BUILD step 3).
        builder.Property(e => e.TenantId);
        builder.Property(e => e.ActorUserId);
        builder.Property(e => e.At);
        builder.Property(e => e.ApplicationId);
        builder.Property(e => e.CandidateId);
        builder.Property(e => e.PositionId);
        builder.Property(e => e.Action).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.CandidateBusinessId).HasMaxLength(CandidateBusinessId.MaxLength);
        builder.Property(e => e.FromStage).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.ToStage).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.ArchiveReason).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(e => e.Sequence).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.ApplicationId, e.Sequence });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.Restrict);
    }
}
