using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>
/// The one write path of CVs (spec 0015, Clarify, Import later): given a candidate, the file bytes and how it arrived,
/// it checks the retention end, reads and masks the file, seals the original and the masked evidence text, stores the
/// CV and appends its record in one transaction. Upload, replace and remove go through here, and a later import
/// (backlog B-95) calls <see cref="AttachAsync"/> with <see cref="CvArrival.Import"/>. Nothing is kept or recorded for a
/// refused file. The file is read before any row is locked; replace and remove hold the CV row (<c>FOR UPDATE</c>) and
/// compare the CV the screen showed. Lock order: CV row, then the inserts (key share on organization, user, candidate).
/// </summary>
public sealed partial class CvAttachment(
    ICurrentUser currentUser,
    ICandidateRepository candidates,
    ICandidateCvRepository cvs,
    ICandidateCvLog log,
    ICvTextExtractor extractor,
    ICvSealer sealer,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    CvLimits limits,
    ILogger<CvAttachment> logger)
{
    private Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>A first CV for a candidate who has none (Requirement 1); two at the same moment leave exactly one (AC-6).</summary>
    public async Task<Guid> AttachAsync(Guid candidateId, byte[] file, CvArrival arrival, CancellationToken cancellationToken)
    {
        Candidate candidate = await WritableAsync(candidateId, cancellationToken);
        if (await cvs.SummaryAsync(candidate.Id, cancellationToken) is not null)
        {
            throw new ConflictException(ConflictException.CvAlreadyExists);
        }

        Prepared prepared = Prepare(candidate, file);
        DateTimeOffset now = clock.GetUtcNow();
        CandidateCv cv = Store(candidate, prepared, file, arrival, now);
        Record(cv, CandidateCvRecordKind.Uploaded, now);
        try
        {
            // One save: the CV and its record in one transaction; the unique candidate key refuses a second CV.
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
        {
            throw new ConflictException(ConflictException.CvAlreadyExists);
        }

        LogChanged(logger, candidate.BusinessId, CandidateCvRecordKind.Uploaded);
        return cv.Id;
    }

    /// <summary>A new file in place of the CV the screen showed (Requirement 6): the old row, its original and its text are deleted in the same step.</summary>
    public async Task<Guid> ReplaceAsync(Guid candidateId, Guid cvId, byte[] file, CancellationToken cancellationToken)
    {
        Candidate candidate = await WritableAsync(candidateId, cancellationToken);
        if ((await cvs.SummaryAsync(candidate.Id, cancellationToken))?.Id != cvId)
        {
            throw new ConflictException(ConflictException.CvChanged);
        }

        Prepared prepared = Prepare(candidate, file);
        Guid replacement = await unitOfWork.InTransactionAsync(
            async token =>
            {
                await HoldAsync(candidate.Id, cvId, token);
                await cvs.DeleteAsync(cvId, token);
                DateTimeOffset now = clock.GetUtcNow();
                CandidateCv cv = Store(candidate, prepared, file, CvArrival.Upload, now);
                Record(cv, CandidateCvRecordKind.Replaced, now);
                await unitOfWork.SaveChangesAsync(token);
                return cv.Id;
            },
            cancellationToken);
        LogChanged(logger, candidate.BusinessId, CandidateCvRecordKind.Replaced);
        return replacement;
    }

    /// <summary>Deletes the CV the screen showed, after HR confirmed (Requirement 6); also after the retention end.</summary>
    public async Task RemoveAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken)
    {
        Candidate candidate = await candidates.FindAsync(candidateId, cancellationToken) ?? throw new NotFoundException();
        await unitOfWork.InTransactionAsync(
            async token =>
            {
                await HoldAsync(candidate.Id, cvId, token);
                StoredCvSummary removed = await cvs.SummaryAsync(candidate.Id, token) ?? throw new ConflictException(ConflictException.CvChanged);
                await cvs.DeleteAsync(cvId, token);
                log.Append(new CandidateCvRecord(
                    Guid.CreateVersion7(clock.GetUtcNow()), candidate.TenantId, ActorId, candidate.Id, cvId, CandidateCvRecordKind.Removed, removed.Arrival, removed.Format, removed.TextState, clock.GetUtcNow()));
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
        LogChanged(logger, candidate.BusinessId, CandidateCvRecordKind.Removed);
    }

    /// <summary>The candidate inside the organization (another organization's is not found), its retention end not passed.</summary>
    private async Task<Candidate> WritableAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        Candidate candidate = await candidates.FindAsync(candidateId, cancellationToken) ?? throw new NotFoundException();
        return candidate.RetentionEnded(CandidateDates.Today(clock)) ? throw new ConflictException(ConflictException.CvRetentionEnded) : candidate;
    }

    /// <summary>Holds the candidate's CV row; the CV the screen showed must still be the current one.</summary>
    private async Task HoldAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken)
    {
        if (await cvs.LockCurrentAsync(candidateId, cancellationToken) != cvId)
        {
            throw new ConflictException(ConflictException.CvChanged);
        }
    }

    /// <summary>
    /// Reads the file and masks its text with the candidate's recorded name and contact data; the unmasked text goes no
    /// further. Reading and masking share the time limit (review M-3 of round 2): past it the file is refused as too slow.
    /// </summary>
    private Prepared Prepare(Candidate candidate, byte[] file)
    {
        long started = clock.GetTimestamp();
        CvExtraction extraction = extractor.Extract(file);
        IReadOnlyList<CvSection>? masked = extraction.TextState == CvTextState.TextRead
            ? EvidenceRedactor.Redact(extraction.Sections, new CvIdentity(candidate.FullName, candidate.Email, candidate.Phone), () =>
            {
                if (clock.GetElapsedTime(started) > limits.ReadTimeLimit)
                {
                    throw new FileRefusedException(FileRefusedException.TooSlow);
                }
            })
            : null;
        return new Prepared(extraction.Format, extraction.PageCount, extraction.TextState, masked);
    }

    private CandidateCv Store(Candidate candidate, Prepared prepared, byte[] file, CvArrival arrival, DateTimeOffset now)
    {
        Guid id = Guid.CreateVersion7(now);
        byte[] original = sealer.Seal(file, new CvBinding(candidate.TenantId, candidate.Id, id, CvPart.Original));
        byte[]? evidence = prepared.Masked is null
            ? null
            : sealer.Seal(CvEvidenceDocument.Serialize(prepared.Masked), new CvBinding(candidate.TenantId, candidate.Id, id, CvPart.EvidenceText));
        CandidateCv cv = CandidateCv.Attach(
            id, candidate.TenantId, candidate.Id, prepared.Format, file.Length, prepared.PageCount, prepared.TextState, arrival, ActorId, now,
            EvidenceRedactor.RedactionVersion, original, evidence);
        cvs.Add(cv);
        return cv;
    }

    private void Record(CandidateCv cv, CandidateCvRecordKind kind, DateTimeOffset now) =>
        log.Append(new CandidateCvRecord(Guid.CreateVersion7(now), cv.TenantId, ActorId, cv.CandidateId, cv.Id, kind, cv.Arrival, cv.Format, cv.TextState, now));

    /// <summary>A log line names the candidate by business id only (AC-9).</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "CV {Kind} for candidate {CandidateBusinessId}")]
    private static partial void LogChanged(ILogger logger, string candidateBusinessId, CandidateCvRecordKind kind);

    private sealed record Prepared(CvFormat Format, int? PageCount, CvTextState TextState, IReadOnlyList<CvSection>? Masked)
    {
        public override string ToString() => $"{nameof(Prepared)} {{ Format = {Format}, TextState = {TextState} }}";
    }
}
