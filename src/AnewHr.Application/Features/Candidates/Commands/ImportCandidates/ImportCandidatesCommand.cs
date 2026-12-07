using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Candidates.Import;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Candidates.Commands.ImportCandidates;

/// <summary>
/// HR imports the applicants of one Open position from a CSV file (spec 0022, Requirements 1–6): every row becomes a new
/// candidate with an application in Screening, masked — all or nothing. <see cref="Confirmed"/> is the person's
/// confirmation that the people applied and that each row's consent and retention end are as recorded with them. The file
/// is bytes only: its name and declared type never reach the Application.
/// </summary>
public sealed record ImportCandidatesCommand(Guid PositionId, bool Confirmed, ReadOnlyMemory<byte> File) : IRequest<ImportResult>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The file holds personal data: the text form names the position and the byte count only (Known traps).</summary>
    public override string ToString() => $"{nameof(ImportCandidatesCommand)} {{ PositionId = {PositionId}, Confirmed = {Confirmed}, Bytes = {File.Length} }}";
}

/// <summary>How many candidates the import created, each with one application.</summary>
public sealed record ImportResult(int Created);

/// <summary>
/// One transaction, in this order (plan 0022, Ordered steps 4; Risks; fix round 1): the position's share lock (not
/// found, not Open) → the file read and its rules → the organization's candidate numbers reserved (the counter row is
/// held from here: two imports, or an import and a hand recording, run one after the other) → the position's capacity
/// → the row rules → the match against candidates already on file; the count and the match therefore see the other
/// import's committed rows (a share lock on the position alone does not order two imports) → any refusal refuses the
/// whole import, and the rollback gives the numbers back → else every candidate, application and record of change, one
/// audit entry with its count, one save. Lock order: position (share), then the counter, then new rows — the order of
/// <c>AddApplication</c> (position) and <c>RecordCandidate</c> (counter), so no cycle.
/// </summary>
public sealed partial class ImportCandidatesCommandHandler(
    CandidateManagement management,
    ICandidateRepository candidates,
    ICandidateNumberAllocator numbers,
    IApplicationRepository applications,
    ICandidateChangeLog candidateLog,
    IApplicationChangeLog applicationLog,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    IWebhookOutbox webhooks,
    TimeProvider timeProvider,
    ILogger<ImportCandidatesCommandHandler> logger)
    : IRequestHandler<ImportCandidatesCommand, ImportResult>
{
    /// <summary>The most applications a position holds after an import: the board's limit (B-69).</summary>
    public const int PositionLimit = IPipelineRepository.PipelineLimit;

    public async Task<ImportResult> Handle(ImportCandidatesCommand request, CancellationToken cancellationToken)
    {
        try
        {
            if (!request.Confirmed)
            {
                throw ImportRefusedException.File(ImportRefusedException.NotConfirmed);
            }

            int created = await unitOfWork.InTransactionAsync(ct => ImportAsync(request, ct), cancellationToken);

            // Logs name the position and counts only, never a value of the file (AC-5).
            LogImported(logger, request.PositionId, created);
            return new ImportResult(created);
        }
        catch (ImportRefusedException refused)
        {
            LogRefused(logger, request.PositionId, refused.Code, refused.Lines);
            throw;
        }
    }

    private async Task<int> ImportAsync(ImportCandidatesCommand request, CancellationToken ct)
    {
        Guid tenantId = management.TenantId;
        Guid actorId = management.ActorId;
        PositionStatus status = await applications.ShareLockPositionAsync(request.PositionId, ct) ?? throw new NotFoundException();
        if (status != PositionStatus.Open)
        {
            throw new ConflictException(ConflictException.PositionNotOpen);
        }

        CsvReadResult read = CandidateCsvReader.Read(request.File.Span);
        LogRead(logger, request.PositionId, read.Rows.Count, read.Refusal ?? "none");
        if (read.Refusal is { } fileRefusal)
        {
            throw ImportRefusedException.File(fileRefusal, read.RefusalRow);
        }

        // The counter row is taken before the count and the match: every import of the organization takes it, so a
        // parallel import's applications and candidates are committed and seen (AC-4, AC-6; review round 1, M-2).
        int first = await numbers.ReserveAsync(tenantId, read.Rows.Count, ct);
        int held = await applications.CountForPositionAsync(request.PositionId, ct);
        if (held + read.Rows.Count > PositionLimit)
        {
            throw ImportRefusedException.Capacity(PositionLimit - held);
        }

        ImportRowsResult rows = CandidateImportRows.Check(read.Rows, management.Today);
        (IReadOnlySet<string> emailKeys, IReadOnlySet<string> phoneDigits) = await candidates.MatchContactsAsync(rows.EmailKeys, rows.PhoneDigits, ct);
        rows.AddOnFile(emailKeys, phoneDigits);
        if (rows.Refusals.Count > 0)
        {
            throw ImportRefusedException.Rows(rows.Refusals);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        AuditLogEntry entry = AuditLogEntry.ForImport(Guid.CreateVersion7(now), tenantId, actorId, request.PositionId, now);
        auditLog.Append(entry, new AuditImportDetail(entry, rows.Candidates.Count));
        int number = first;
        List<WebhookEventDraft> events = new(rows.Candidates.Count);
        foreach (ImportCandidateRow row in rows.Candidates)
        {
            var candidate = Candidate.Create(
                Guid.CreateVersion7(now), tenantId, number++, row.FullName, row.Email, row.Phone, row.Source, row.ConsentStatus, row.ConsentDate, row.RetentionEndsOn, actorId, now);
            var application = JobApplication.Create(Guid.CreateVersion7(now), tenantId, candidate.Id, request.PositionId, actorId, now);
            candidates.Add(candidate);
            applications.Add(application);
            events.Add(WebhookEventDraft.Created(now, request.PositionId, candidate.BusinessId, application.Stage));
            candidateLog.Append(new CandidateChangeRecord(Guid.CreateVersion7(now), tenantId, actorId, candidate.Id, CandidateChangeKind.Created, now, null, candidate.ConsentStatus, entry.Id));
            applicationLog.Append(new ApplicationChangeRecord(
                Guid.CreateVersion7(now), tenantId, actorId, application.Id, candidate.Id, request.PositionId, ApplicationChangeKind.Created, now, application.Stage, entry.Id));
        }

        // Spec 0024 (AC-3): one event per application created, queued once for the whole file in this transaction.
        await webhooks.QueueManyAsync(events, ct);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
        {
            // New rows have no version anyone else changed: a collision means the counter and the table disagree.
            throw new InvalidOperationException("An imported business id is already taken: the candidate number counter and the candidates disagree.", exception);
        }

        return rows.Candidates.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Candidate import file for position {PositionId} read: {Rows} rows, file refusal {Refusal}")]
    private static partial void LogRead(ILogger logger, Guid positionId, int rows, string refusal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Candidate import into position {PositionId} created {Created} candidates")]
    private static partial void LogImported(ILogger logger, Guid positionId, int created);

    [LoggerMessage(Level = LogLevel.Information, Message = "Candidate import into position {PositionId} refused: {Code}, {Lines} lines")]
    private static partial void LogRefused(ILogger logger, Guid positionId, string code, int lines);
}
