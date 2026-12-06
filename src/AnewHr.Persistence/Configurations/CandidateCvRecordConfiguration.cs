using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The CV record (spec 0015, Requirement 9; S6): append-only (trigger <c>candidate_cv_records_append_only</c> and
/// <c>candidate_cv_records_no_truncate</c>, so the application identity may only read and add, spec 0012). No file, name,
/// size or text column. <c>cv_id</c> has no foreign key: the CV it names may be deleted since.
/// </summary>
internal sealed class CandidateCvRecordConfiguration : IEntityTypeConfiguration<CandidateCvRecord>
{
    public const string TableName = "candidate_cv_records";

    public void Configure(EntityTypeBuilder<CandidateCvRecord> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_candidate_cv_records_kind", $"kind IN ({Names<CandidateCvRecordKind>()})");
            t.HasCheckConstraint("ck_candidate_cv_records_arrival", $"arrival IN ({Names<CvArrival>()})");
            t.HasCheckConstraint("ck_candidate_cv_records_format", $"format IN ({Names<CvFormat>()})");
            t.HasCheckConstraint("ck_candidate_cv_records_text_state", $"text_state IN ({Names<CvTextState>()})");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Sequence).UseIdentityAlwaysColumn();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.Arrival).HasConversion<string>().HasMaxLength(8);
        builder.Property(r => r.Format).HasConversion<string>().HasMaxLength(8);
        builder.Property(r => r.TextState).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.CvId).IsRequired();

        // Get-only members are mapped explicitly (Known traps, spec 0009: a generated migration can miss them).
        builder.Property(r => r.At).IsRequired();
        builder.Property(r => r.ActorUserId).IsRequired();
        builder.Property(r => r.CandidateId).IsRequired();
        builder.HasIndex(r => r.Sequence).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.CandidateId, r.Sequence });
        builder.HasOne<Candidate>().WithMany().HasForeignKey(r => r.CandidateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    private static string Names<T>()
        where T : struct, Enum => string.Join(',', Enum.GetNames<T>().Select(n => $"'{n}'"));
}
