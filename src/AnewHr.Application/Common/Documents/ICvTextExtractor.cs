namespace AnewHr.Application.Common.Documents;

/// <summary>
/// Reads a CV file's text without running anything in it (spec 0015, Clarify, Extraction): recognizes PDF or DOCX by
/// content, checks every limit of <see cref="CvLimits"/>, and answers the text by source. A file that may not be kept
/// is refused with <see cref="Errors.FileRefusedException"/> and its reason.
/// </summary>
public interface ICvTextExtractor
{
    CvExtraction Extract(byte[] file);
}
