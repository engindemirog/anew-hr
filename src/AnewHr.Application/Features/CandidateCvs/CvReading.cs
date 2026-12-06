using System.Security.Cryptography;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Candidates;
using AnewHr.Domain.Recruiting;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>
/// What HR reads of a CV (spec 0015, Requirements 1, 5 and 6): the card, the original and the masked evidence text. Every
/// lookup goes through the candidate inside the organization (another organization's is not found, S4). After the
/// retention end nothing of the CV is shown or downloaded; only its id stays, for removal. A stored part that does not
/// open is answered as an error, never as another person's file (AC-8), and the log names the business id only.
/// </summary>
public sealed partial class CvReading(
    ICandidateRepository candidates,
    ICandidateCvRepository cvs,
    ICvSealer sealer,
    IStaffDirectory staff,
    TimeProvider clock,
    ILogger<CvReading> logger) : IMaskedCvTextReader
{
    public async Task<CandidateCvView> ViewAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        Candidate candidate = await FindAsync(candidateId, cancellationToken);
        bool ended = candidate.RetentionEnded(CandidateDates.Today(clock));
        StoredCvSummary? stored = await cvs.SummaryAsync(candidate.Id, cancellationToken);
        if (stored is null || ended)
        {
            return new CandidateCvView(candidate.Id, ended, stored?.Id, null);
        }

        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync([stored.UploadedByUserId], cancellationToken);
        return new CandidateCvView(
            candidate.Id,
            ended,
            stored.Id,
            new CvView(stored.Id, stored.Format, stored.SizeBytes, stored.PageCount, stored.UploadedAt, names.GetValueOrDefault(stored.UploadedByUserId, string.Empty), stored.TextState));
    }

    /// <summary>The original file exactly as uploaded, named <c>A-NNNN-cv.pdf</c> or <c>.docx</c>.</summary>
    public async Task<CvOriginal> OriginalAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken)
    {
        (Candidate candidate, CandidateCv cv) = await ReadableAsync(candidateId, cvId, cancellationToken);
        byte[] content = Open(candidate, cv, CvPart.Original, cv.OriginalSealed);
        return new CvOriginal(cv.Id, cv.Format, $"{candidate.BusinessId}-cv.{(cv.Format == CvFormat.Pdf ? "pdf" : "docx")}", content);
    }

    /// <summary>The masked evidence text by section; a CV with no text found has none.</summary>
    public async Task<CvEvidenceTextView> EvidenceTextAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken)
    {
        (Candidate candidate, CandidateCv cv) = await ReadableAsync(candidateId, cvId, cancellationToken);
        if (cv.EvidenceSealed is not { } evidence)
        {
            throw new ConflictException(ConflictException.CvNoText);
        }

        return new CvEvidenceTextView(cv.Id, cv.Format, CvEvidenceDocument.Deserialize(Open(candidate, cv, CvPart.EvidenceText, evidence)));
    }

    /// <summary>
    /// Recruiting's published read of a CV's masked evidence text for the match matrix (spec 0016; S2, S7): the masked
    /// text of this CV upload, page by page, and nothing else — never the original file. Refused like
    /// <see cref="EvidenceTextAsync"/>: another organization's candidate is not found, a passed retention end, a CV no
    /// longer current and a CV without text are conflicts.
    /// </summary>
    public async Task<MaskedCvText> MaskedPagesAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken)
    {
        (Candidate candidate, CandidateCv cv) = await ReadableAsync(candidateId, cvId, cancellationToken);
        if (cv.EvidenceSealed is not { } evidence)
        {
            throw new ConflictException(ConflictException.CvNoText);
        }

        IReadOnlyList<CvSection> sections = CvEvidenceDocument.Deserialize(Open(candidate, cv, CvPart.EvidenceText, evidence));
        return new MaskedCvText(cv.Id, cv.Format == CvFormat.Pdf, [.. sections.Select(s => new MaskedCvPage(s.Number, s.Text))]);
    }

    private async Task<Candidate> FindAsync(Guid candidateId, CancellationToken cancellationToken) =>
        await candidates.FindAsync(candidateId, cancellationToken) ?? throw new NotFoundException();

    private async Task<(Candidate Candidate, CandidateCv Cv)> ReadableAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken)
    {
        Candidate candidate = await FindAsync(candidateId, cancellationToken);
        if (candidate.RetentionEnded(CandidateDates.Today(clock)))
        {
            throw new ConflictException(ConflictException.CvRetentionEnded);
        }

        CandidateCv cv = await cvs.FindAsync(candidate.Id, cvId, cancellationToken) ?? throw new ConflictException(ConflictException.CvChanged);
        return (candidate, cv);
    }

    private byte[] Open(Candidate candidate, CandidateCv cv, CvPart part, byte[] sealedValue)
    {
        try
        {
            return sealer.Open(sealedValue, new CvBinding(candidate.TenantId, candidate.Id, cv.Id, part));
        }
        catch (CryptographicException)
        {
            LogUnreadable(logger, candidate.BusinessId, part);
            throw new CvUnreadableException();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The stored CV of candidate {CandidateBusinessId} does not open ({Part})")]
    private static partial void LogUnreadable(ILogger logger, string candidateBusinessId, CvPart part);
}
