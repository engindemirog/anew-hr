using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The current CV of a candidate (spec 0015): an ordinary table — replacing or removing a CV deletes its row (S3), and a
/// replacement is a new row with a new id, so a later table that depends on a CV (the match matrix, B-74) references
/// <c>candidate_cvs.id</c> and goes with it. One CV per candidate (<see cref="CandidateIndex"/>). The original and the
/// masked evidence text are sealed (<c>bytea</c>, never readable without the installation secret key); no file name and no
/// unmasked text are stored. The checks repeat the domain's rules.
/// </summary>
internal sealed class CandidateCvConfiguration : IEntityTypeConfiguration<CandidateCv>
{
    public const string TableName = "candidate_cvs";

    /// <summary>One CV per candidate: two uploads at the same moment leave exactly one (spec 0015, AC-6).</summary>
    public const string CandidateIndex = "ux_candidate_cvs_tenant_id_candidate_id";

    public void Configure(EntityTypeBuilder<CandidateCv> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_candidate_cvs_format", $"format IN ({Names<CvFormat>()})");
            t.HasCheckConstraint("ck_candidate_cvs_text_state", $"text_state IN ({Names<CvTextState>()})");
            t.HasCheckConstraint("ck_candidate_cvs_arrival", $"arrival IN ({Names<CvArrival>()})");
            t.HasCheckConstraint("ck_candidate_cvs_size", $"size_bytes BETWEEN 1 AND {CandidateCv.MaxSizeBytes}");
            t.HasCheckConstraint("ck_candidate_cvs_pages", $"(format = 'Pdf') = (page_count IS NOT NULL) AND (page_count IS NULL OR page_count BETWEEN 1 AND {CandidateCv.MaxPages})");
            t.HasCheckConstraint("ck_candidate_cvs_evidence", "(text_state = 'TextRead') = (evidence_sealed IS NOT NULL)");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Format).HasConversion<string>().HasMaxLength(8);
        builder.Property(c => c.TextState).HasConversion<string>().HasMaxLength(16);
        builder.Property(c => c.Arrival).HasConversion<string>().HasMaxLength(8);
        builder.Property(c => c.SizeBytes).IsRequired();
        builder.Property(c => c.PageCount);
        builder.Property(c => c.RedactionVersion).IsRequired();
        builder.Property(c => c.OriginalSealed).IsRequired();
        builder.Property(c => c.EvidenceSealed);
        builder.HasIndex(c => new { c.TenantId, c.CandidateId }).IsUnique().HasDatabaseName(CandidateIndex);
        builder.HasOne<Candidate>().WithMany().HasForeignKey(c => c.CandidateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    private static string Names<T>()
        where T : struct, Enum => string.Join(',', Enum.GetNames<T>().Select(n => $"'{n}'"));
}
