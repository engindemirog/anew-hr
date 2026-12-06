using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// A candidate's current CV (spec 0015): one per candidate, a new <see cref="Id"/> per upload, so a later evidence quote
/// can name the CV it read (B-74). It keeps the original file and the masked evidence text, both sealed with a key
/// outside the database and bound to the organization, the candidate and this id (S3, S4); the unmasked text and the
/// uploaded file name are never kept. Replacing or removing a CV deletes this row (a real deletion, S3): a replacement
/// is a new row with a new id, so anything that depends on a CV goes with it.
/// </summary>
public sealed class CandidateCv : ITenantOwned
{
    /// <summary>The largest file accepted: 5 MB (spec 0015, Limits).</summary>
    public const int MaxSizeBytes = 5 * 1024 * 1024;

    /// <summary>The most pages a PDF may have (spec 0015, Limits).</summary>
    public const int MaxPages = 20;

    private CandidateCv()
    {
        OriginalSealed = [];
    }

    private CandidateCv(Guid id, Guid tenantId, Guid candidateId)
        : this()
    {
        Id = id;
        TenantId = tenantId;
        CandidateId = candidateId;
    }

    /// <summary>
    /// A CV whose file was recognized and read (spec 0015, Requirement 1). A text-read CV carries its sealed masked
    /// evidence text; a CV with no text found carries none (Requirement 3). A PDF has its page count, a DOCX none.
    /// </summary>
    public static CandidateCv Attach(
        Guid id,
        Guid tenantId,
        Guid candidateId,
        CvFormat format,
        int sizeBytes,
        int? pageCount,
        CvTextState textState,
        CvArrival arrival,
        Guid uploadedByUserId,
        DateTimeOffset uploadedAt,
        int redactionVersion,
        byte[] originalSealed,
        byte[]? evidenceSealed)
    {
        ArgumentNullException.ThrowIfNull(originalSealed);
        if (sizeBytes is < 1 or > MaxSizeBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeBytes));
        }

        if ((format == CvFormat.Pdf) != pageCount.HasValue || pageCount is < 1 or > MaxPages)
        {
            throw new ArgumentException("A PDF has 1 to 20 pages; a DOCX has no page count.", nameof(pageCount));
        }

        if ((textState == CvTextState.TextRead) != (evidenceSealed is not null))
        {
            throw new ArgumentException("A masked evidence text exists exactly when the text was read.", nameof(evidenceSealed));
        }

        return new CandidateCv(id, tenantId, candidateId)
        {
            Format = format,
            SizeBytes = sizeBytes,
            PageCount = pageCount,
            TextState = textState,
            Arrival = arrival,
            UploadedByUserId = uploadedByUserId,
            UploadedAt = uploadedAt.ToUniversalTime(),
            RedactionVersion = redactionVersion,
            OriginalSealed = originalSealed,
            EvidenceSealed = evidenceSealed,
        };
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid CandidateId { get; private set; }

    public CvFormat Format { get; private set; }

    public int SizeBytes { get; private set; }

    /// <summary>A PDF's pages; none for a DOCX.</summary>
    public int? PageCount { get; private set; }

    public CvTextState TextState { get; private set; }

    public CvArrival Arrival { get; private set; }

    public Guid UploadedByUserId { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    /// <summary>The masking rules the evidence text was made with; masking can be rerun from the original.</summary>
    public int RedactionVersion { get; private set; }

    /// <summary>The original file, sealed (never readable without the installation secret key).</summary>
    public byte[] OriginalSealed { get; private set; }

    /// <summary>The masked evidence text, sealed; none when no text was found.</summary>
    public byte[]? EvidenceSealed { get; private set; }

    /// <summary>The CV holds personal data: its text form names the CV only (spec 0015, AC-9).</summary>
    public override string ToString() => $"{nameof(CandidateCv)} {{ Id = {Id}, Format = {Format}, TextState = {TextState} }}";
}
