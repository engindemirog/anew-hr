using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using Microsoft.Extensions.Logging;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;
using ValidationExceptionModel = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationExceptionModel;

namespace AnewHr.Application.Features.Pipeline;

/// <summary>One application of a bulk move and the version the board showed for it (spec 0020, Clarify, Two people at once).</summary>
public sealed record BulkMoveItem(Guid ApplicationId, uint Version);

/// <summary>What a bulk move answers (spec 0020): how many applications moved, and the stage they are in now.</summary>
public sealed record BulkMoveView(int Moved, ApplicationStage Stage);

/// <summary>
/// The one write path of the pipeline (spec 0011; S1, S6): every move, archive and restore goes through
/// <see cref="DecideAsync"/>, and every bulk move through <see cref="DecideManyAsync"/> (spec 0020); each changes the
/// applications and appends their audit log entries and rationales or notes in one transaction. No other code turns
/// an <see cref="ApplicationDecision"/> into a change (architecture test).
/// </summary>
public sealed partial class PipelineDecisions(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IPipelineRepository pipeline,
    IAuditLog auditLog,
    ApplicationViews views,
    IUnitOfWork unitOfWork,
    IWebhookOutbox webhooks,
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
    /// <item>let the application decide; a decision without a move reason needs <paramref name="rationale"/>, a move
    /// with <see cref="MoveReason.Other"/> needs it as its note, any other move takes it as an optional note (spec 0020,
    /// plan amendment A-3: these refusals name their field);</item>
    /// <item>save it under its <c>xmin</c> check with the entry and the rationale or note.</item>
    /// </list>
    /// A refusal at any step changes nothing and appends nothing.
    /// </summary>
    public Task<ApplicationView> DecideAsync(
        Guid applicationId,
        uint version,
        string? rationale,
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
                    throw Refusal(refused.Reason);
                }

                var entry = AuditLogEntry.ForApplication(Guid.CreateVersion7(now), ActorId, found.Application, found.CandidateBusinessId, decision);
                auditLog.Append(entry, TextOf(entry, decision, rationale));

                // Spec 0024 (AC-3): a move forward or back reports a stage change, in this transaction; archive and restore report nothing.
                if (decision.Action == AuditAction.ApplicationMoved)
                {
                    await webhooks.QueueAsync(WebhookEventDraft.StageChanged(now, found.Application.PositionId, found.CandidateBusinessId, decision.From, decision.To), token);
                }

                try
                {
                    await unitOfWork.SaveChangesAsync(token);
                }
                catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
                {
                    throw new ConflictException(ConflictException.ApplicationChanged);
                }

                // The candidate by business id only, never the rationale (docs/security.md, Logs; AC-8).
                LogDecided(logger, found.Application.Id, found.CandidateBusinessId, entry.Action, decision.From, decision.To);
                return await views.ViewAsync(found, token);
            },
            cancellationToken);

    /// <summary>
    /// A bulk move (spec 0020, Requirement 4): the ticked applications of one position's <paramref name="from"/> stage
    /// one step forward with one reason (already checked against the next stage's list; <paramref name="decide"/>
    /// moves one application with it, as the handler wrote it) and an optional <paramref name="note"/> — all or none.
    /// In one transaction:
    /// <list type="number">
    /// <item>hold every ticked row in one statement ordered by id (<c>FOR UPDATE</c>), so two overlapping batches, or
    /// a batch and a single move, acquire in the same order and one waits for the other (AC-6; plan, Risks);</item>
    /// <item>find each through the row rule and check it — found, of the position, unchanged since the board showed it,
    /// not archived, in <paramref name="from"/>, retention end not passed — collecting every refusal;</item>
    /// <item>any refusal: throw them all (<see cref="BulkMoveRefusedException"/>), before any change;</item>
    /// <item>else move each, oldest application first, appending one entry each with the reason and one shared bulk
    /// reference, and its own copy of the note (<see cref="MoveReason.Other"/> without one is refused); save once; a
    /// save that finds a row changed meanwhile refuses the whole batch, naming every application.</item>
    /// </list>
    /// </summary>
    public Task<BulkMoveView> DecideManyAsync(
        Guid positionId,
        ApplicationStage from,
        IReadOnlyList<BulkMoveItem> items,
        string? note,
        Func<JobApplication, DateTimeOffset, ApplicationDecision> decide,
        CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(
            async token =>
            {
                Guid[] ids = [.. items.Select(i => i.ApplicationId).Order()];
                await pipeline.LockManyAsync(ids, token);
                Dictionary<Guid, PipelineApplication> found = (await pipeline.FindManyAsync(ids, visibility.Scope, token)).ToDictionary(f => f.Application.Id);
                DateTimeOffset now = timeProvider.GetUtcNow();
                DateOnly today = views.Today;

                List<BulkMoveRefusal> refused = [];
                foreach (BulkMoveItem item in items)
                {
                    if (!found.TryGetValue(item.ApplicationId, out PipelineApplication? application))
                    {
                        refused.Add(new BulkMoveRefusal(item.ApplicationId, null, NotFoundCode));
                        continue;
                    }

                    string? code = application.Application.PositionId != positionId ? OtherPositionCode
                        : pipeline.VersionOf(application.Application) != item.Version ? ConflictException.ApplicationChanged
                        : application.Application.IsArchived ? ConflictException.ApplicationArchived
                        : application.Application.Stage != from ? NotInStageCode
                        : application.RetentionEndsOn < today ? ConflictException.RetentionEnded
                        : null;
                    if (code is not null)
                    {
                        refused.Add(new BulkMoveRefusal(item.ApplicationId, application.CandidateBusinessId, code));
                    }
                }

                if (refused.Count > 0)
                {
                    throw new BulkMoveRefusedException(refused);
                }

                Guid bulkMoveId = Guid.CreateVersion7(now);
                string? text = CandidateText(note);
                ApplicationStage to = from + 1;

                // The entries are written oldest application first (spec 0020, Self-critique). EF Core orders the inserts
                // of one table by key, not by the order they were added, so the ids are handed out in ascending order
                // along the applications' order: the key order and the intended order are then the same.
                PipelineApplication[] oldestFirst = [.. found.Values.OrderBy(f => f.Application.AppliedAt).ThenBy(f => f.Application.Id)];
                Queue<Guid> entryIds = new(Enumerable.Range(0, oldestFirst.Length).Select(_ => Guid.CreateVersion7(now)).Order());
                List<WebhookEventDraft> events = new(oldestFirst.Length);
                foreach (PipelineApplication application in oldestFirst)
                {
                    ApplicationDecision decision;
                    try
                    {
                        decision = decide(application.Application, now);
                    }
                    catch (ApplicationDecisionRefusedException refusal)
                    {
                        throw Refusal(refusal.Reason);
                    }

                    // Defence in depth (review round 1, I-3): the validator already refuses Other without a note; the
                    // write path refuses it too, before anything is saved, so no caller records an Other that says nothing.
                    if (text is null && decision.MoveReason == MoveReason.Other)
                    {
                        throw FieldRefusal(nameof(note), DecisionRules.NoteRequired);
                    }

                    var entry = AuditLogEntry.ForApplication(entryIds.Dequeue(), ActorId, application.Application, application.CandidateBusinessId, decision, bulkMoveId);
                    auditLog.Append(entry, text is null ? null : new AuditRationale(entry.Id, entry.TenantId, text));
                    events.Add(WebhookEventDraft.StageChanged(now, application.Application.PositionId, application.CandidateBusinessId, decision.From, decision.To));
                }

                // Spec 0024 (AC-3): one stage change per application moved, oldest first, queued in this transaction.
                await webhooks.QueueManyAsync(events, token);

                try
                {
                    await unitOfWork.SaveChangesAsync(token);
                }
                catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
                {
                    // Another decision committed on one of them before the save (its xmin check): which one is not
                    // known, so the refusal names every application of the batch as changed meanwhile, in the order
                    // sent, and the bulk answer's contract holds (review round 1, I-2). Nothing was saved.
                    throw new BulkMoveRefusedException(
                        [.. items.Select(i => new BulkMoveRefusal(i.ApplicationId, found[i.ApplicationId].CandidateBusinessId, ConflictException.ApplicationChanged))]);
                }

                foreach (PipelineApplication application in found.Values)
                {
                    LogDecided(logger, application.Application.Id, application.CandidateBusinessId, AuditAction.ApplicationMoved, from, to);
                }

                LogBulkMoved(logger, bulkMoveId, found.Count, from, to);
                return new BulkMoveView(found.Count, to);
            },
            cancellationToken);

    /// <summary>A refused id outside the person's scope: nothing about it is told (spec 0020, AC-5).</summary>
    public const string NotFoundCode = "applications.not-found";

    /// <summary>An application of another position than the batch's.</summary>
    public const string OtherPositionCode = "applications.other-position";

    /// <summary>An application no longer (or never) in the batch's stage.</summary>
    public const string NotInStageCode = "applications.not-in-stage";

    /// <summary>Text of a rationale or note: none when blank (a note of spaces only is no note; spec 0020, Clarify, The note).</summary>
    private static string? CandidateText(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>The rationale or note of a single decision, by the rules of spec 0020 (plan amendment A-3).</summary>
    private static AuditRationale? TextOf(AuditLogEntry entry, ApplicationDecision decision, string? rationale)
    {
        string? text = CandidateText(rationale);
        if (text is null && decision.MoveReason is null)
        {
            // A step back, an archive and a restore need a written rationale (BR-01 as reworded by spec 0020).
            throw FieldRefusal(nameof(rationale), "validation.required");
        }

        if (text is null && decision.MoveReason == MoveReason.Other)
        {
            throw FieldRefusal(nameof(rationale), DecisionRules.NoteRequired);
        }

        return text is null ? null : new AuditRationale(entry.Id, entry.TenantId, text);
    }

    private static Exception Refusal(ApplicationRefusal reason) => reason switch
    {
        ApplicationRefusal.Archived => new ConflictException(ConflictException.ApplicationArchived),
        ApplicationRefusal.NotArchived => new ConflictException(ConflictException.ApplicationNotArchived),
        ApplicationRefusal.ReasonRequired => FieldRefusal("reason", DecisionRules.ReasonRequired),
        ApplicationRefusal.ReasonNotAllowed => FieldRefusal("reason", DecisionRules.ReasonNotAllowed),
        _ => new ConflictException(ConflictException.StageTransition),
    };

    private static ValidationException FieldRefusal(string field, string code) =>
        new([new ValidationExceptionModel { Property = field, Errors = [code] }]);

    [LoggerMessage(Level = LogLevel.Information, Message = "Application {ApplicationId} of candidate {CandidateBusinessId}: {Action} {FromStage} -> {ToStage}")]
    private static partial void LogDecided(ILogger logger, Guid applicationId, string candidateBusinessId, AuditAction action, ApplicationStage fromStage, ApplicationStage toStage);

    [LoggerMessage(Level = LogLevel.Information, Message = "Bulk move {BulkMoveId}: {Count} applications {FromStage} -> {ToStage}")]
    private static partial void LogBulkMoved(ILogger logger, Guid bulkMoveId, int count, ApplicationStage fromStage, ApplicationStage toStage);
}

/// <summary>
/// The rationale rule of every decision (spec 0011, Requirement 2): given, not blank, 10 to 1000 characters after
/// trimming, a character being a code point as the database counts it (review round 1, M-1). Spec 0020: the note
/// of a forward move follows the same bounds when written; a blank one is none.
/// </summary>
public static class DecisionRules
{
    public const string RationaleTooShort = "applications.rationale-too-short";
    public const string RationaleTooLong = "applications.rationale-too-long";

    /// <summary>A forward move without a reason (spec 0020, Requirement 2).</summary>
    public const string ReasonRequired = "applications.reason-required";

    /// <summary>A reason not on the target stage's list, or a reason with a step back (spec 0020, Requirements 2 and 3).</summary>
    public const string ReasonNotAllowed = "applications.reason-not-allowed";

    /// <summary>A reason that is not a move reason at all (the archive's code, reused).</summary>
    public const string ReasonInvalid = "applications.reason-invalid";

    /// <summary><i>Other</i> without a note (spec 0020, Clarify, The note).</summary>
    public const string NoteRequired = "applications.note-required";

    /// <summary>A bulk move of no application or more than <see cref="BulkMax"/> (spec 0020, Limits).</summary>
    public const string BulkSize = "applications.bulk-size";

    /// <summary>The same application twice in one bulk move.</summary>
    public const string BulkDuplicate = "applications.bulk-duplicate";

    /// <summary>The most applications of one bulk move (spec 0020, Clarify, Bulk move).</summary>
    public const int BulkMax = 50;

    /// <summary>The value is never echoed back: an error names the field and the code only.</summary>
    public static void Rationale<T>(IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("validation.required")
            .Must(r => AuditRationale.LengthOf(r) >= AuditRationale.MinLength).WithMessage(RationaleTooShort)
            .Must(r => AuditRationale.LengthOf(r) <= AuditRationale.MaxLength).WithMessage(RationaleTooLong);

    /// <summary>A note, or a rationale whose need depends on the stage (spec 0020): absent or blank is none here; else 10 to 1000 like a rationale.</summary>
    public static void Note<T>(IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(r => string.IsNullOrWhiteSpace(r) || AuditRationale.LengthOf(r) >= AuditRationale.MinLength).WithMessage(RationaleTooShort)
            .Must(r => string.IsNullOrWhiteSpace(r) || AuditRationale.LengthOf(r) <= AuditRationale.MaxLength).WithMessage(RationaleTooLong);
}
