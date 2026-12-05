using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.Pipeline;

/// <summary>
/// The one write path of the pipeline (spec 0011; S1, S6): every move, archive and restore goes through
/// <see cref="DecideAsync"/>, which changes the application and appends its audit log entry and rationale in one
/// transaction. No other code turns an <see cref="ApplicationDecision"/> into a change (architecture test).
/// </summary>
public sealed partial class PipelineDecisions(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IPipelineRepository pipeline,
    IAuditLog auditLog,
    ApplicationViews views,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<PipelineDecisions> logger)
{
    public Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>
    /// In one transaction (lock order: the application row, then the inserts' key-share locks on the tenant, the
    /// actor and the application; plan 0011, Risks):
    /// <list type="number">
    /// <item>hold the application's row (<c>FOR UPDATE</c>), so a second decision on it waits here;</item>
    /// <item>find it through the row rule (another organization's, or a foreign position's, is not found);</item>
    /// <item>refuse an outdated view ("changed meanwhile");</item>
    /// <item>read the clock only now (plan 0010, A-8), and refuse a passed retention end where it applies;</item>
    /// <item>let the application decide, then save it under its <c>xmin</c> check with the entry and the rationale.</item>
    /// </list>
    /// A refusal at any step changes nothing and appends nothing.
    /// </summary>
    public Task<ApplicationView> DecideAsync(
        Guid applicationId,
        uint version,
        string rationale,
        bool refusedAfterRetentionEnd,
        Func<JobApplication, DateTimeOffset, ApplicationDecision> decide,
        CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(
            async token =>
            {
                await pipeline.LockAsync(applicationId, token);
                PipelineApplication found = await pipeline.FindAsync(applicationId, visibility.Scope, token) ?? throw new NotFoundException();
                if (pipeline.VersionOf(found.Application) != version)
                {
                    throw new ConflictException(ConflictException.ApplicationChanged);
                }

                DateTimeOffset now = timeProvider.GetUtcNow();
                if (refusedAfterRetentionEnd && found.RetentionEndsOn < views.Today)
                {
                    throw new ConflictException(ConflictException.RetentionEnded);
                }

                ApplicationDecision decision;
                try
                {
                    decision = decide(found.Application, now);
                }
                catch (ApplicationDecisionRefusedException refused)
                {
                    throw new ConflictException(refused.Reason switch
                    {
                        ApplicationRefusal.Archived => ConflictException.ApplicationArchived,
                        ApplicationRefusal.NotArchived => ConflictException.ApplicationNotArchived,
                        _ => ConflictException.StageTransition,
                    });
                }

                var entry = AuditLogEntry.ForApplication(Guid.CreateVersion7(now), ActorId, found.Application, found.CandidateBusinessId, decision);
                auditLog.Append(entry, new AuditRationale(entry.Id, entry.TenantId, rationale));
                try
                {
                    await unitOfWork.SaveChangesAsync(token);
                }
                catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
                {
                    throw new ConflictException(ConflictException.ApplicationChanged);
                }

                // The candidate by business id only, never the rationale (docs/security.md, Logs; AC-8).
                LogDecided(logger, entry.ApplicationId, entry.CandidateBusinessId, entry.Action, entry.FromStage, entry.ToStage);
                return await views.ViewAsync(found, token);
            },
            cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Application {ApplicationId} of candidate {CandidateBusinessId}: {Action} {FromStage} -> {ToStage}")]
    private static partial void LogDecided(ILogger logger, Guid applicationId, string candidateBusinessId, AuditAction action, ApplicationStage fromStage, ApplicationStage toStage);
}

/// <summary>
/// The rationale rule of every decision (spec 0011, Requirement 2): given, not blank, 10 to 1000 characters after
/// trimming, a character being a code point as the database counts it (review round 1, M-1).
/// </summary>
public static class DecisionRules
{
    public const string RationaleTooShort = "applications.rationale-too-short";
    public const string RationaleTooLong = "applications.rationale-too-long";

    /// <summary>The value is never echoed back: an error names the field and the code only.</summary>
    public static void Rationale<T>(IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("validation.required")
            .Must(r => AuditRationale.LengthOf(r) >= AuditRationale.MinLength).WithMessage(RationaleTooShort)
            .Must(r => AuditRationale.LengthOf(r) <= AuditRationale.MaxLength).WithMessage(RationaleTooLong);
}
