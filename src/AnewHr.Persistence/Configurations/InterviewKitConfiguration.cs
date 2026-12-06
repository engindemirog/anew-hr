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
/// One interview question answer (spec 0018): append-only (<c>interview_question_runs_append_only</c>). No column can hold
/// CV words: model and engine version have spec 0013's shapes, the language is a tag, the CV is an id without a foreign key.
/// </summary>
internal sealed class InterviewQuestionRunConfiguration : IEntityTypeConfiguration<InterviewQuestionRun>
{
    public const string TableName = "interview_question_runs";

    public void Configure(EntityTypeBuilder<InterviewQuestionRun> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_interview_question_runs_model", $"model ~ '{AuditEngineDetail.ModelShape}'");
            t.HasCheckConstraint("ck_interview_question_runs_engine_version", $"engine_version ~ '{AuditEngineDetail.EngineVersionShape}'");
            t.HasCheckConstraint("ck_interview_question_runs_language", "language ~ '^[a-z]{2,3}(-[A-Z][a-z]{3})?(-([A-Z]{2}|[0-9]{3}))?$'");
            t.HasCheckConstraint("ck_interview_question_runs_set_aside", "set_aside_by_rules >= 0 AND set_aside_protected >= 0");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Sequence).UseIdentityAlwaysColumn();
        builder.Property(r => r.ApplicationId);
        builder.Property(r => r.AssessmentId);
        builder.Property(r => r.CvId);
        builder.Property(r => r.Model).HasMaxLength(MatchAssessment.ModelMaxLength).IsRequired();
        builder.Property(r => r.EngineVersion).HasMaxLength(MatchAssessment.EngineVersionMaxLength).IsRequired();
        builder.Property(r => r.Language).HasMaxLength(LanguageTag.MaxLength).IsRequired();
        builder.Property(r => r.SetAsideByRules);
        builder.Property(r => r.SetAsideProtected);
        builder.Property(r => r.RequestedByUserId);
        builder.Property(r => r.RequestedAt);
        builder.HasIndex(r => r.Sequence).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.ApplicationId, r.Sequence });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(r => r.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MatchAssessment>().WithMany().HasForeignKey(r => r.AssessmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>A kept suggestion (spec 0018): append-only (<c>interview_question_suggestions_append_only</c>), no text.</summary>
internal sealed class InterviewQuestionSuggestionConfiguration : IEntityTypeConfiguration<InterviewQuestionSuggestion>
{
    public const string TableName = "interview_question_suggestions";

    public void Configure(EntityTypeBuilder<InterviewQuestionSuggestion> builder)
    {
        builder.ToTable(TableName, t => t.HasCheckConstraint("ck_interview_question_suggestions_place", $"place BETWEEN 1 AND {InterviewQuestionRun.MaxSuggestions}"));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.RunId);
        builder.Property(s => s.CriterionId);
        builder.Property(s => s.Place).HasColumnType("smallint");
        builder.HasIndex(s => new { s.RunId, s.Place }).IsUnique();
        builder.HasOne<InterviewQuestionRun>().WithMany().HasForeignKey(s => s.RunId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Criterion>().WithMany().HasForeignKey(s => s.CriterionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// A suggestion's sealed words (spec 0018; S3; plan amendment A-6): an ordinary table, never updated (trigger
/// <c>interview_question_suggestion_texts_no_update</c>, deliberately not <c>_append_only</c>), deleted with the CV upload
/// the run's assessment read by <c>ON DELETE CASCADE</c>.
/// </summary>
internal sealed class InterviewQuestionSuggestionTextConfiguration : IEntityTypeConfiguration<InterviewQuestionSuggestionText>
{
    public const string TableName = "interview_question_suggestion_texts";

    public void Configure(EntityTypeBuilder<InterviewQuestionSuggestionText> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(t => t.SuggestionId);
        builder.Property(t => t.SuggestionId).ValueGeneratedNever();
        builder.Property(t => t.CvId);
        builder.Property(t => t.Sealed).IsRequired();
        builder.HasIndex(t => t.CvId);
        builder.HasOne<InterviewQuestionSuggestion>().WithOne().HasForeignKey<InterviewQuestionSuggestionText>(t => t.SuggestionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CandidateCv>().WithMany().HasForeignKey(t => t.CvId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(t => t.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>The one decision on a suggestion (spec 0018): append-only (<c>interview_question_decisions_append_only</c>), keyed by the suggestion.</summary>
internal sealed class InterviewQuestionDecisionConfiguration : IEntityTypeConfiguration<InterviewQuestionDecision>
{
    public const string TableName = "interview_question_decisions";

    public void Configure(EntityTypeBuilder<InterviewQuestionDecision> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_interview_question_decisions_kind", "kind IN ('Accepted','AcceptedWithChanges','Dismissed')");
            t.HasCheckConstraint("ck_interview_question_decisions_question", "(kind = 'Dismissed') = (kit_question_id IS NULL)");
        });
        builder.HasKey(d => d.SuggestionId);
        builder.Property(d => d.SuggestionId).ValueGeneratedNever();
        builder.Property(d => d.Kind).HasConversion<string>().HasMaxLength(24);
        builder.Property(d => d.KitQuestionId);
        builder.Property(d => d.ActorUserId);
        builder.Property(d => d.At);
        builder.HasIndex(d => d.KitQuestionId).IsUnique();
        builder.HasOne<InterviewQuestionSuggestion>().WithOne().HasForeignKey<InterviewQuestionDecision>(d => d.SuggestionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InterviewKitQuestion>().WithOne().HasForeignKey<InterviewQuestionDecision>(d => d.KitQuestionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// A kit question (spec 0018): append-only (<c>interview_kit_questions_append_only</c>); the organization's own text with
/// its lengths checked by the database too (code points, trimmed, no line break).
/// </summary>
internal sealed class InterviewKitQuestionConfiguration : IEntityTypeConfiguration<InterviewKitQuestion>
{
    public const string TableName = "interview_kit_questions";

    public void Configure(EntityTypeBuilder<InterviewKitQuestion> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_interview_kit_questions_origin", "origin IN ('EngineAccepted','EngineEdited','Human')");
            t.HasCheckConstraint("ck_interview_kit_questions_suggestion", "(origin = 'Human') = (suggestion_id IS NULL)");
            t.HasCheckConstraint(
                "ck_interview_kit_questions_question",
                $"char_length(question) BETWEEN {InterviewTexts.QuestionMin} AND {InterviewTexts.QuestionMax} AND question = btrim(question) AND strpos(question, E'\\n') = 0 AND strpos(question, E'\\r') = 0");
            t.HasCheckConstraint(
                "ck_interview_kit_questions_listen_for",
                $"listen_for IS NULL OR (char_length(listen_for) BETWEEN {InterviewTexts.ListenForMin} AND {InterviewTexts.ListenForMax} AND listen_for = btrim(listen_for) AND strpos(listen_for, E'\\n') = 0 AND strpos(listen_for, E'\\r') = 0)");
        });
        builder.HasKey(q => q.Id);
        builder.Property(q => q.Id).ValueGeneratedNever();
        builder.Property(q => q.Sequence).UseIdentityAlwaysColumn();
        builder.Property(q => q.ApplicationId);
        builder.Property(q => q.CriterionId);
        builder.Property(q => q.Origin).HasConversion<string>().HasMaxLength(16);
        builder.Property(q => q.SuggestionId);
        builder.Property(q => q.Question).HasMaxLength(InterviewTexts.QuestionMax).IsRequired();
        builder.Property(q => q.ListenFor).HasMaxLength(InterviewTexts.ListenForMax);
        builder.Property(q => q.AddedByUserId);
        builder.Property(q => q.AddedAt);
        builder.HasIndex(q => q.Sequence).IsUnique();
        builder.HasIndex(q => q.SuggestionId).IsUnique();
        builder.HasIndex(q => new { q.TenantId, q.ApplicationId, q.Sequence });
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(q => q.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Criterion>().WithMany().HasForeignKey(q => q.CriterionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InterviewQuestionSuggestion>().WithOne().HasForeignKey<InterviewKitQuestion>(q => q.SuggestionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(q => q.AddedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(q => q.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>A kit question's removal (spec 0018): append-only (<c>interview_kit_question_removals_append_only</c>), one per question.</summary>
internal sealed class InterviewKitQuestionRemovalConfiguration : IEntityTypeConfiguration<InterviewKitQuestionRemoval>
{
    public const string TableName = "interview_kit_question_removals";

    public void Configure(EntityTypeBuilder<InterviewKitQuestionRemoval> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(r => r.QuestionId);
        builder.Property(r => r.QuestionId).ValueGeneratedNever();
        builder.Property(r => r.ActorUserId);
        builder.Property(r => r.At);
        builder.HasOne<InterviewKitQuestion>().WithOne().HasForeignKey<InterviewKitQuestionRemoval>(r => r.QuestionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// An interview scorecard (spec 0018): append-only (<c>interview_scorecards_append_only</c>); a scorecard is replaced at most
/// once (<c>replaces_id</c> unique), so a concurrent double replace has one winner.
/// </summary>
internal sealed class InterviewScorecardConfiguration : IEntityTypeConfiguration<InterviewScorecard>
{
    public const string TableName = "interview_scorecards";

    public void Configure(EntityTypeBuilder<InterviewScorecard> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Sequence).UseIdentityAlwaysColumn();
        builder.Property(s => s.ApplicationId);
        builder.Property(s => s.AuthorUserId);
        builder.Property(s => s.InterviewDate);
        builder.Property(s => s.ReplacesId);
        builder.Property(s => s.At);
        builder.HasIndex(s => s.Sequence).IsUnique();
        builder.HasIndex(s => s.ReplacesId).IsUnique();
        builder.HasIndex(s => new { s.TenantId, s.ApplicationId, s.Sequence });
        builder.HasOne<InterviewScorecard>().WithOne().HasForeignKey<InterviewScorecard>(s => s.ReplacesId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(s => s.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>A scorecard's finding of one criterion (spec 0018): append-only (<c>interview_scorecard_findings_append_only</c>), no text.</summary>
internal sealed class ScorecardFindingConfiguration : IEntityTypeConfiguration<ScorecardFinding>
{
    public const string TableName = "interview_scorecard_findings";

    public void Configure(EntityTypeBuilder<ScorecardFinding> builder)
    {
        builder.ToTable(TableName, t =>
        {
            t.HasCheckConstraint("ck_interview_scorecard_findings_finding", "finding IN ('Met','NotMet','StillUnclear','NotCovered')");
            t.HasCheckConstraint("ck_interview_scorecard_findings_place", $"place BETWEEN 1 AND {Position.MaxCriteria}");
        });
        builder.HasKey(f => new { f.ScorecardId, f.CriterionId });
        builder.Property(f => f.Place).HasColumnType("smallint");
        builder.Property(f => f.Finding).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(f => new { f.ScorecardId, f.Place }).IsUnique();
        builder.HasOne<InterviewScorecard>().WithMany().HasForeignKey(f => f.ScorecardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Criterion>().WithMany().HasForeignKey(f => f.CriterionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(f => f.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>A finding's note (spec 0018), in its own row as spec 0011's rationales: append-only (<c>interview_scorecard_notes_append_only</c>).</summary>
internal sealed class ScorecardNoteConfiguration : IEntityTypeConfiguration<ScorecardNote>
{
    public const string TableName = "interview_scorecard_notes";

    public void Configure(EntityTypeBuilder<ScorecardNote> builder)
    {
        builder.ToTable(TableName, t => t.HasCheckConstraint(
            "ck_interview_scorecard_notes_note", $"char_length(note) BETWEEN 1 AND {InterviewTexts.NoteMax} AND note = btrim(note, E' \\t\\n\\r')"));
        builder.HasKey(n => new { n.ScorecardId, n.CriterionId });
        builder.Property(n => n.Note).HasMaxLength(InterviewTexts.NoteMax).IsRequired();
        builder.HasOne<ScorecardFinding>().WithOne().HasForeignKey<ScorecardNote>(n => new { n.ScorecardId, n.CriterionId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(n => n.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// The "already running" claim of an application's question request (spec 0018, AC-4): an ordinary table, one row per
/// application while a request runs. Only <see cref="Repositories.InterviewKitRepository"/> writes it, in single statements.
/// </summary>
internal sealed class InterviewQuestionClaim : Domain.Common.ITenantOwned
{
    public Guid TenantId { get; private set; }

    public Guid ApplicationId { get; private set; }

    public Guid ClaimId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }
}

internal sealed class InterviewQuestionClaimConfiguration : IEntityTypeConfiguration<InterviewQuestionClaim>
{
    public const string TableName = "interview_question_claims";

    public void Configure(EntityTypeBuilder<InterviewQuestionClaim> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(c => new { c.TenantId, c.ApplicationId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JobApplication>().WithMany().HasForeignKey(c => c.ApplicationId).OnDelete(DeleteBehavior.Restrict);
    }
}
