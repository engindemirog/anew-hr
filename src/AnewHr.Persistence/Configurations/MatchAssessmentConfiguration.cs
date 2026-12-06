using AnewHr.Domain.Audit;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// One match assessment (spec 0016): append-only (the migration adds triggers named <c>match_assessments_append_only</c>
/// and <c>match_assessments_no_truncate</c>, which spec 0012's rights run detects). No column can hold CV words: the model
/// and engine version have spec 0013's fixed shapes, the language is a tag, the CV is an id without a foreign key (the CV
/// may be gone, the record stays). <c>sequence</c> orders an application's assessments.
/// </summary>
internal sealed class MatchAssessmentConfiguration : IEntityTypeConfiguration<MatchAssessment>
{
    public const string TableName = "match_assessments";

    public void Configure(EntityTypeBuilder<MatchAssessment> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_match_assessments_model", $"model ~ '{AuditEngineDetail.ModelShape}'");
            t.HasCheckConstraint("ck_match_assessments_engine_version", $"engine_version ~ '{AuditEngineDetail.EngineVersionShape}'");
            t.HasCheckConstraint("ck_match_assessments_explanation_language", "explanation_language ~ '^[a-z]{2,3}(-[A-Z][a-z]{3})?(-([A-Z]{2}|[0-9]{3}))?$'");
            t.HasCheckConstraint("ck_match_assessments_criteria_revision", "criteria_revision >= 0");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Sequence).UseIdentityAlwaysColumn();
        builder.Property(a => a.CvId);
        builder.Property(a => a.CriteriaRevision);
        builder.Property(a => a.Model).HasMaxLength(MatchAssessment.ModelMaxLength).IsRequired();
        builder.Property(a => a.EngineVersion).HasMaxLength(MatchAssessment.EngineVersionMaxLength).IsRequired();
        builder.Property(a => a.ExplanationLanguage).HasMaxLength(LanguageTag.MaxLength).IsRequired();
        builder.HasIndex(a => a.Sequence).IsUnique();
        builder.HasIndex(a => new { a.TenantId, a.ApplicationId, a.Sequence });
        builder.HasMany(a => a.Rows).WithOne().HasForeignKey(r => r.AssessmentId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(a => a.Rows).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(a => a.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// One row of an assessment (spec 0016): append-only (<c>match_assessment_rows_append_only</c>), verdicts only — the
/// shown verdict is the engine's or <c>Uncertain</c>, nothing else.
/// </summary>
internal sealed class MatchAssessmentRowConfiguration : IEntityTypeConfiguration<MatchAssessmentRow>
{
    public const string TableName = "match_assessment_rows";

    public void Configure(EntityTypeBuilder<MatchAssessmentRow> builder)
    {
        string verdicts = "('Met','NotMet','Uncertain')";
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_match_assessment_rows_engine_verdict", $"engine_verdict IN {verdicts}");
            t.HasCheckConstraint("ck_match_assessment_rows_shown_verdict", "shown_verdict = engine_verdict OR shown_verdict = 'Uncertain'");
            t.HasCheckConstraint("ck_match_assessment_rows_place", $"place BETWEEN 1 AND {Position.MaxCriteria}");
            t.HasCheckConstraint("ck_match_assessment_rows_passages_dropped", "passages_dropped >= 0");
        });
        builder.HasKey(r => new { r.AssessmentId, r.CriterionId });
        builder.Property(r => r.Place).HasColumnType("smallint");
        builder.Property(r => r.EngineVerdict).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.ShownVerdict).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.PassagesDropped);
        builder.Ignore(r => r.PassageNotFound);
        builder.HasIndex(r => new { r.AssessmentId, r.Place }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Criterion>().WithMany().HasForeignKey(r => r.CriterionId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// A row's sealed words (spec 0016; S3): an ordinary table, never updated (trigger <c>match_assessment_evidence_no_update</c>,
/// deliberately not named <c>_append_only</c>), deleted with the CV upload it came from by <c>ON DELETE CASCADE</c>.
/// </summary>
internal sealed class MatchAssessmentEvidenceConfiguration : IEntityTypeConfiguration<MatchAssessmentEvidence>
{
    public const string TableName = "match_assessment_evidence";

    public void Configure(EntityTypeBuilder<MatchAssessmentEvidence> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(e => new { e.AssessmentId, e.CriterionId });
        builder.Property(e => e.Sealed).IsRequired();
        builder.HasIndex(e => e.CvId);
        builder.HasOne<MatchAssessmentRow>().WithOne().HasForeignKey<MatchAssessmentEvidence>(e => new { e.AssessmentId, e.CriterionId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CandidateCv>().WithMany().HasForeignKey(e => e.CvId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>A person's verdict on a row (spec 0016): append-only (<c>match_human_verdicts_append_only</c>), no text.</summary>
internal sealed class HumanVerdictConfiguration : IEntityTypeConfiguration<HumanVerdict>
{
    public const string TableName = "match_human_verdicts";

    public void Configure(EntityTypeBuilder<HumanVerdict> builder)
    {
        builder.ToTable(TableName, t => t.HasCheckConstraint("ck_match_human_verdicts_verdict", "verdict IN ('Met','NotMet','Uncertain')"));
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Sequence).UseIdentityAlwaysColumn();
        builder.Property(v => v.Verdict).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(v => v.Sequence).IsUnique();
        builder.HasIndex(v => new { v.TenantId, v.AssessmentId, v.CriterionId, v.Sequence });
        builder.HasOne<MatchAssessmentRow>().WithMany().HasForeignKey(v => new { v.AssessmentId, v.CriterionId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(v => v.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(v => v.ActorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>A human verdict's note (spec 0016), in its own row as spec 0011's rationales: append-only (<c>match_human_verdict_notes_append_only</c>).</summary>
internal sealed class HumanVerdictNoteConfiguration : IEntityTypeConfiguration<HumanVerdictNote>
{
    public const string TableName = "match_human_verdict_notes";

    public void Configure(EntityTypeBuilder<HumanVerdictNote> builder)
    {
        builder.ToTable(TableName, t => t.HasCheckConstraint(
            "ck_match_human_verdict_notes_note", $"char_length(note) BETWEEN {HumanVerdictNote.MinLength} AND {HumanVerdictNote.MaxLength} AND note = btrim(note, E' \\t\\n\\r')"));
        builder.HasKey(n => n.VerdictId);
        builder.Property(n => n.VerdictId).ValueGeneratedNever();
        builder.Property(n => n.Note).HasMaxLength(HumanVerdictNote.MaxLength).IsRequired();
        builder.HasOne<HumanVerdict>().WithOne().HasForeignKey<HumanVerdictNote>(n => n.VerdictId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(n => n.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// The "already running" claim of an application (spec 0016, AC-4): an ordinary table, one row per application while an
/// assessment runs. Only <see cref="Repositories.MatchAssessmentRepository"/> writes it, in single atomic statements.
/// </summary>
internal sealed class MatchAssessmentClaim : Domain.Common.ITenantOwned
{
    public Guid TenantId { get; private set; }

    public Guid ApplicationId { get; private set; }

    public Guid ClaimId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }
}

internal sealed class MatchAssessmentClaimConfiguration : IEntityTypeConfiguration<MatchAssessmentClaim>
{
    public const string TableName = "match_assessment_runs";

    public void Configure(EntityTypeBuilder<MatchAssessmentClaim> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(c => new { c.TenantId, c.ApplicationId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(c => c.ApplicationId).OnDelete(DeleteBehavior.Restrict);
    }
}
