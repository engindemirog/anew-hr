using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// Candidates (spec 0010). Personal data lives in <c>full_name</c>, <c>email</c> and <c>phone</c> only (S3);
/// the checks repeat the domain's rules so no write from anywhere stores a candidate without contact data or
/// with a consent date that does not fit its status.
/// </summary>
internal sealed class CandidateConfiguration : IEntityTypeConfiguration<Candidate>
{
    /// <summary>PostgreSQL's row version (<c>xmin</c>): a consent change based on an older one updates no row and fails (Requirement 5).</summary>
    public const string Version = "Version";

    /// <summary>The second line of defence behind the counter: one business id per organization (AC-2).</summary>
    public const string BusinessIdIndex = "ux_candidates_tenant_id_business_id";

    public void Configure(EntityTypeBuilder<Candidate> builder)
    {
        builder.ToTable("candidates", t =>
        {
            t.HasCheckConstraint("ck_candidates_contact", "email IS NOT NULL OR phone IS NOT NULL");
            t.HasCheckConstraint("ck_candidates_source", "source IN ('Email','Referral','JobBoard','Other')");
            t.HasCheckConstraint("ck_candidates_consent_status", "consent_status IN ('NotGiven','Given','Withdrawn')");
            t.HasCheckConstraint("ck_candidates_consent_date", "(consent_status = 'NotGiven') = (consent_date IS NULL)");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Number).HasColumnName("business_number");
        builder.Property(c => c.BusinessId).HasMaxLength(CandidateBusinessId.MaxLength).IsRequired();
        builder.Property(c => c.FullName).HasMaxLength(Candidate.FullNameMaxLength).IsRequired();
        builder.Property(c => c.Email).HasMaxLength(Candidate.EmailMaxLength);
        builder.Property(c => c.Phone).HasMaxLength(Candidate.PhoneMaxLength);
        builder.Property(c => c.Source).HasConversion<string>().HasMaxLength(16);
        builder.Property(c => c.ConsentStatus).HasConversion<string>().HasMaxLength(16);
        builder.Property<uint>(Version).IsRowVersion();
        builder.HasIndex(c => new { c.TenantId, c.BusinessId }).IsUnique().HasDatabaseName(BusinessIdIndex);
        builder.HasIndex(c => new { c.TenantId, c.Number }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
