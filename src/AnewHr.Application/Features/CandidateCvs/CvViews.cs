using AnewHr.Application.Common.Documents;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>
/// The CV as the candidate's card shows it to HR (spec 0015, Requirement 1): format, size, pages (a PDF), when and by
/// whom it was uploaded, and its text state. <see cref="CvId"/> goes back with a replace, a remove, a download and the
/// evidence text, so an action on a CV changed meanwhile is refused (Requirement 6). No file name, no text.
/// </summary>
public sealed record CvView(Guid CvId, CvFormat Format, int SizeBytes, int? PageCount, DateTimeOffset UploadedAt, string UploadedByName, CvTextState TextState)
{
    public override string ToString() => $"{nameof(CvView)} {{ CvId = {CvId}, Format = {Format}, TextState = {TextState} }}";
}

/// <summary>
/// The CV card of a candidate (spec 0015, User experience): no CV (<see cref="CvId"/> none), a CV (<see cref="Cv"/>), or
/// — once the candidate's retention end has passed — only the id of the CV still on file, which can only be removed;
/// nothing else of it is shown (Requirement 6).
/// </summary>
public sealed record CandidateCvView(Guid CandidateId, bool RetentionEnded, Guid? CvId, CvView? Cv)
{
    public override string ToString() => $"{nameof(CandidateCvView)} {{ CandidateId = {CandidateId}, RetentionEnded = {RetentionEnded}, CvId = {CvId} }}";
}

/// <summary>The masked evidence text of a CV, by section (a PDF's pages), exactly as stored (spec 0015, Requirement 5).</summary>
public sealed record CvEvidenceTextView(Guid CvId, CvFormat Format, IReadOnlyList<CvSection> Sections)
{
    /// <summary>CV text: never in a log line (AC-9).</summary>
    public override string ToString() => $"{nameof(CvEvidenceTextView)} {{ CvId = {CvId}, Sections = {Sections.Count} }}";
}

/// <summary>The original file exactly as uploaded, named after the candidate's business id (spec 0015, Requirement 5).</summary>
public sealed record CvOriginal(Guid CvId, CvFormat Format, string FileName, byte[] Content)
{
    public const string PdfContentType = "application/pdf";
    public const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public string ContentType => Format == CvFormat.Pdf ? PdfContentType : DocxContentType;

    /// <summary>The file: never in a log line (AC-9).</summary>
    public override string ToString() => $"{nameof(CvOriginal)} {{ CvId = {CvId}, Format = {Format}, Length = {Content.Length} }}";
}
