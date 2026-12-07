using System.Linq.Expressions;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Common;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Localization;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using AnewHr.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Contexts;

/// <param name="integrationCaller">
/// Spec 0023 (plan A-11): the verified integration key of an integration request, the tenant's only other source. Optional, so
/// the migration run and tests that build a context by hand stay unchanged.
/// </param>
public sealed class AnewHrDbContext(DbContextOptions<AnewHrDbContext> options, ICurrentUser currentUser, IIntegrationCaller? integrationCaller = null) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<SecondFactor> SecondFactors => Set<SecondFactor>();

    public DbSet<RecoveryCode> RecoveryCodes => Set<RecoveryCode>();

    public DbSet<SignInThrottle> SignInThrottles => Set<SignInThrottle>();

    public DbSet<SetupLink> SetupLinks => Set<SetupLink>();

    public DbSet<UserChangeRecord> UserChangeRecords => Set<UserChangeRecord>();

    public DbSet<Language> Languages => Set<Language>();

    public DbSet<Translation> Translations => Set<Translation>();

    public DbSet<Position> Positions => Set<Position>();

    public DbSet<PositionChangeRecord> PositionChangeRecords => Set<PositionChangeRecord>();

    public DbSet<Criterion> Criteria => Set<Criterion>();

    public DbSet<CriterionChangeRecord> CriterionChangeRecords => Set<CriterionChangeRecord>();

    public DbSet<Candidate> Candidates => Set<Candidate>();

    public DbSet<CandidateChangeRecord> CandidateChangeRecords => Set<CandidateChangeRecord>();

    public DbSet<JobApplication> Applications => Set<JobApplication>();

    public DbSet<ApplicationChangeRecord> ApplicationChangeRecords => Set<ApplicationChangeRecord>();

    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();

    public DbSet<AuditRationale> AuditRationales => Set<AuditRationale>();

    public DbSet<AuditEngineDetail> AuditEngineDetails => Set<AuditEngineDetail>();

    public DbSet<AuditExportDetail> AuditExportDetails => Set<AuditExportDetail>();

    public DbSet<AuditImportDetail> AuditImportDetails => Set<AuditImportDetail>();

    public DbSet<EngineProviderSetup> EngineProviderSetups => Set<EngineProviderSetup>();

    public DbSet<CriteriaSuggestionRun> CriteriaSuggestionRuns => Set<CriteriaSuggestionRun>();

    public DbSet<CriterionSuggestion> CriterionSuggestions => Set<CriterionSuggestion>();

    public DbSet<SuggestionDecision> SuggestionDecisions => Set<SuggestionDecision>();

    /// <summary>Spec 0015: a candidate's current CV, sealed.</summary>
    public DbSet<CandidateCv> CandidateCvs => Set<CandidateCv>();

    /// <summary>Spec 0015: the append-only record of CV changes.</summary>
    public DbSet<CandidateCvRecord> CandidateCvRecords => Set<CandidateCvRecord>();

    /// <summary>Spec 0016: match assessments and their rows (append-only).</summary>
    public DbSet<MatchAssessment> MatchAssessments => Set<MatchAssessment>();

    public DbSet<MatchAssessmentRow> MatchAssessmentRows => Set<MatchAssessmentRow>();

    /// <summary>Spec 0016: a row's sealed words, deleted with the CV they came from.</summary>
    public DbSet<MatchAssessmentEvidence> MatchAssessmentEvidence => Set<MatchAssessmentEvidence>();

    /// <summary>Spec 0016: human verdicts and their notes (append-only).</summary>
    public DbSet<HumanVerdict> HumanVerdicts => Set<HumanVerdict>();

    public DbSet<HumanVerdictNote> HumanVerdictNotes => Set<HumanVerdictNote>();

    internal DbSet<Configurations.MatchAssessmentClaim> MatchAssessmentClaims => Set<Configurations.MatchAssessmentClaim>();

    public DbSet<InterviewQuestionRun> InterviewQuestionRuns => Set<InterviewQuestionRun>();

    public DbSet<InterviewQuestionSuggestion> InterviewQuestionSuggestions => Set<InterviewQuestionSuggestion>();

    public DbSet<InterviewQuestionSuggestionText> InterviewQuestionSuggestionTexts => Set<InterviewQuestionSuggestionText>();

    public DbSet<InterviewQuestionDecision> InterviewQuestionDecisions => Set<InterviewQuestionDecision>();

    public DbSet<InterviewKitQuestion> InterviewKitQuestions => Set<InterviewKitQuestion>();

    public DbSet<InterviewKitQuestionRemoval> InterviewKitQuestionRemovals => Set<InterviewKitQuestionRemoval>();

    public DbSet<InterviewScorecard> InterviewScorecards => Set<InterviewScorecard>();

    public DbSet<ScorecardFinding> ScorecardFindings => Set<ScorecardFinding>();

    public DbSet<ScorecardNote> ScorecardNotes => Set<ScorecardNote>();

    internal DbSet<Configurations.InterviewQuestionClaim> InterviewQuestionClaims => Set<Configurations.InterviewQuestionClaim>();

    /// <summary>Spec 0023: integration keys and their append-only records.</summary>
    public DbSet<IntegrationKey> IntegrationKeys => Set<IntegrationKey>();

    public DbSet<IntegrationKeyChangeRecord> IntegrationKeyChangeRecords => Set<IntegrationKeyChangeRecord>();

    public DbSet<IntegrationCallRecord> IntegrationCallRecords => Set<IntegrationCallRecord>();

    /// <summary>Spec 0024: webhook endpoints, their append-only change records, events and attempt records, and the delivery queue.</summary>
    public DbSet<WebhookEndpoint> WebhookEndpoints => Set<WebhookEndpoint>();

    public DbSet<WebhookEndpointChangeRecord> WebhookEndpointChangeRecords => Set<WebhookEndpointChangeRecord>();

    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    public DbSet<WebhookAttemptRecord> WebhookAttemptRecords => Set<WebhookAttemptRecord>();

    internal DbSet<Configurations.CandidateNumberCounter> CandidateNumberCounters => Set<Configurations.CandidateNumberCounter>();

    internal DbSet<Configurations.PositionNumberCounter> PositionNumberCounters => Set<Configurations.PositionNumberCounter>();

    internal DbSet<SetupLock> SetupLocks => Set<SetupLock>();

    /// <summary>The name of the tenant query filter every <see cref="ITenantOwned"/> entity carries (A7).</summary>
    public const string TenantFilterName = "Tenant";

    /// <summary>
    /// The tenant every <see cref="ITenantOwned"/> query is limited to; none when nobody is signed in (BR-09). The verified
    /// integration key's whenever there is one (spec 0023; fix round 1, review L-3: a staff principal on the same request
    /// never wins over it — the integration behaviour refuses that request anyway), else the signed-in person's. The key's
    /// organization is set only after the key passed (AC-5). Never anything the request sends.
    /// </summary>
    public Guid? CurrentTenantId => integrationCaller?.TenantId ?? currentUser.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AnewHrDbContext).Assembly);

        // A7: every tenant-owned entity passes the global tenant filter.
        foreach (Type clrType in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).Where(typeof(ITenantOwned).IsAssignableFrom))
        {
            // Named, so a later filter on the same entity adds to it instead of replacing it (review round 1, I-3).
            modelBuilder.Entity(clrType).HasQueryFilter(TenantFilterName, TenantFilter(clrType));
        }
    }

    private LambdaExpression TenantFilter(Type clrType)
    {
        ParameterExpression entity = Expression.Parameter(clrType, "e");
        Expression tenantId = Expression.Convert(Expression.Property(entity, nameof(ITenantOwned.TenantId)), typeof(Guid?));
        Expression current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
        return Expression.Lambda(Expression.Equal(tenantId, current), entity);
    }
}
