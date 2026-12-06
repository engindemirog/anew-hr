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
/// empty, and all set for a decision (<c>ck_audit_log_entries_subject</c>). Spec 0020: a forward move's reason code
/// and a bulk move's shared reference; the checks hold the reason to a forward step and its target's list (plan
/// 0020, amendment A-4), and a bulk reference to an entry with a reason. Spec 0021: an export entry names its position
/// and nothing else of an application (plan 0021, A-2); its counts live beside it in <c>audit_export_details</c>.
/// Spec 0022: an import entry has the same shape (plan 0022, A-2); its count lives in <c>audit_import_details</c>, and
/// the records of change of what it created name it.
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
            string positions = string.Join(',', Enum.GetValues<AuditAction>().Where(a => a.IsPositionAction()).Select(a => $"'{a}'"));
            t.HasCheckConstraint(
                "ck_audit_log_entries_subject",
                $"CASE WHEN action IN ({decisions})" +
                " THEN application_id IS NOT NULL AND candidate_id IS NOT NULL AND candidate_business_id IS NOT NULL AND position_id IS NOT NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL" +
                $" WHEN action IN ({positions})" +
                " THEN application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NOT NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL" +
                " ELSE application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL END");
            t.HasCheckConstraint("ck_audit_log_entries_move_reason", $"move_reason IN ({string.Join(',', Enum.GetNames<MoveReason>().Select(n => $"'{n}'"))})");
            t.HasCheckConstraint("ck_audit_log_entries_move_reason_action", "move_reason IS NULL OR action = 'ApplicationMoved'");
            t.HasCheckConstraint("ck_audit_log_entries_move_reason_stage", $"move_reason IS NULL OR {MoveReasonSteps}");
            t.HasCheckConstraint("ck_audit_log_entries_bulk", "bulk_move_id IS NULL OR move_reason IS NOT NULL");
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
        builder.Property(e => e.MoveReason).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.BulkMoveId);
        builder.HasIndex(e => e.Sequence).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.BulkMoveId }).HasFilter("bulk_move_id IS NOT NULL");
        builder.HasIndex(e => new { e.TenantId, e.ApplicationId, e.Sequence });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>
    /// Each forward step with its target's reasons (spec 0020, Clarify, The reason lists), from the domain's one list:
    /// <c>(from_stage = 'Screening' AND to_stage = 'Interview' AND move_reason IN (…)) OR …</c>.
    /// </summary>
    internal static string MoveReasonSteps => "(" + string.Join(
        " OR ",
        Enum.GetValues<ApplicationStage>().Where(s => MoveReasons.For(s).Count > 0).Select(to =>
            $"(from_stage = '{to - 1}' AND to_stage = '{to}' AND move_reason IN ({string.Join(',', MoveReasons.For(to).Select(r => $"'{r}'"))}))")) + ")";
}
