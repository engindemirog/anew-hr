using System.Text;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// Reads a CV file (spec 0015, Requirements 1–3): empty and over-size files are refused first, the format is recognized
/// by content, the reader of that format checks its own limits within the time limit, and the text read is counted —
/// over 100,000 characters (Unicode code points) it is refused; below 50 letters or digits it is <i>No text found</i>.
/// Nothing in the file runs: managed readers only, in this process (out-of-process reading is backlog B-92).
/// </summary>
public sealed class CvTextExtractor(CvLimits limits, TimeProvider clock) : ICvTextExtractor
{
    public CvExtraction Extract(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length == 0)
        {
            throw new FileRefusedException(FileRefusedException.Empty);
        }

        if (file.Length > limits.MaxFileBytes)
        {
            throw new FileRefusedException(FileRefusedException.TooLarge);
        }

        var deadline = new CvReadDeadline(clock, limits.ReadTimeLimit);
        CvFormat format = CvFormatSniffer.Sniff(file);
        (int? pageCount, IReadOnlyList<CvSection> sections) = format switch
        {
            CvFormat.Pdf => PdfCvReader.Read(file, limits, deadline) is var (count, pages) ? (count, pages) : default,
            _ => ((int?)null, DocxCvReader.Read(file, limits, deadline)),
        };

        long characters = 0;
        long lettersOrDigits = 0;
        foreach (CvSection section in sections)
        {
            foreach (Rune rune in section.Text.EnumerateRunes())
            {
                characters++;
                if (Rune.IsLetterOrDigit(rune))
                {
                    lettersOrDigits++;
                }
            }
        }

        if (characters > limits.MaxTextCharacters)
        {
            throw new FileRefusedException(FileRefusedException.TextTooLong);
        }

        return new CvExtraction(format, pageCount, sections, lettersOrDigits >= limits.MinLettersOrDigits ? CvTextState.TextRead : CvTextState.NoTextFound);
    }
}
