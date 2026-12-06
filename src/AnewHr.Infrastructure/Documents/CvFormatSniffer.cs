using AnewHr.Application.Common.Errors;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// Recognizes a CV's format by its content, never by the file name or the browser's type (spec 0015, Clarify, Formats):
/// a PDF starts with <c>%PDF-</c> (within its first kilobyte, as readers allow); a DOCX is a zip archive (<c>PK\3\4</c>)
/// whose content types name a Word document — that part is decided by <see cref="DocxCvReader"/> after the archive
/// limits. Everything else (DOC, RTF, ODT, TXT, images, programs, a renamed file) is not supported.
/// </summary>
internal static class CvFormatSniffer
{
    public static CvFormat Sniff(ReadOnlySpan<byte> file)
    {
        if (file.Length >= 4 && file[..4].SequenceEqual("PK\u0003\u0004"u8))
        {
            return CvFormat.Docx;
        }

        if (file[..Math.Min(file.Length, 1024)].IndexOf("%PDF-"u8) >= 0)
        {
            return CvFormat.Pdf;
        }

        throw new FileRefusedException(FileRefusedException.UnsupportedFormat);
    }
}
