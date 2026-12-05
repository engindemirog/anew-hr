using System.Text;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Logging;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// The text of a PDF CV, page by page (spec 0015, Clarify, Extraction), with PdfPig: managed code only, no native library
/// and no external process. Only the pages' text is read, in content order: no annotation, attachment, form, link, action
/// or image is followed or decoded, and nothing in the file runs. Every encrypted PDF is refused as protected — one that
/// needs a password, and one with only usage restrictions too (spec Revision 1: its streams cannot be measured before
/// decryption). A PDF over the page limit, or one that does not parse (damaged, truncated), is refused; so is one whose
/// compressed streams inflate past the budget or whose objects nest too deep, checked before PdfPig reads it
/// (<see cref="PdfStreamScan"/>) and again where PdfPig decodes (<see cref="PdfDecodeGuard"/>).
/// </summary>
internal static class PdfCvReader
{
    public static (int PageCount, IReadOnlyList<CvSection> Pages) Read(byte[] file, CvLimits limits, CvReadDeadline deadline)
    {
        if (!EndsWithEndOfFileMarker(file))
        {
            // A PDF ends with "%%EOF"; a file cut off part-way does not, whatever a lenient parser could still recover.
            throw new FileRefusedException(FileRefusedException.Damaged);
        }

        PdfDecodeGuard guard = PdfDecodeGuard.For(limits);
        try
        {
            // PdfPig has no decompression or nesting limit: a 5 MB PDF is not a 5 MB parse (review M-1). A failure of the
            // scan itself is a damaged file, never an error answer (review L-2 of round 2).
            if (PdfStreamScan.Check(file, limits, deadline))
            {
                throw new FileRefusedException(FileRefusedException.Protected);
            }

            using PdfDocument document = PdfDocument.Open(file, new ParsingOptions
            {
                UseLenientParsing = true,
                SkipMissingFonts = true,
                ClipPaths = false,
                Password = string.Empty,
                Logger = SilentLog.Instance,
                FilterProvider = guard,
            });
            Refused(guard);
            if (document.IsEncrypted)
            {
                throw new FileRefusedException(FileRefusedException.Protected);
            }

            int pageCount = document.NumberOfPages;
            if (pageCount < 1)
            {
                throw new FileRefusedException(FileRefusedException.Damaged);
            }

            if (pageCount > limits.MaxPages)
            {
                throw new FileRefusedException(FileRefusedException.TooManyPages);
            }

            var pages = new List<CvSection>(pageCount);
            for (int number = 1; number <= pageCount; number++)
            {
                deadline.Check();
                Page page = document.GetPage(number);
                pages.Add(new CvSection(number, Lines(ContentOrderTextExtractor.GetText(page))));
                Refused(guard);
            }

            deadline.Check();
            return (pageCount, pages);
        }
        catch (PdfDocumentEncryptedException)
        {
            throw new FileRefusedException(FileRefusedException.Protected);
        }
        catch (FileRefusedException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Any other parsing failure (a refusal PdfPig wrapped included): the guard's refusal, else damaged. The exception's
            // message is not kept (it can quote the file).
            throw new FileRefusedException(guard.Refusal ?? FileRefusedException.Damaged);
        }
    }

    /// <summary>A refusal the guard kept while PdfPig decoded, even if PdfPig swallowed the exception.</summary>
    private static void Refused(PdfDecodeGuard guard)
    {
        if (guard.Refusal is { } code)
        {
            throw new FileRefusedException(code);
        }
    }

    /// <summary>Line breaks as <c>\n</c>, trailing spaces of each line and empty lines at the end removed.</summary>
    private static string Lines(string text)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var builder = new StringBuilder(text.Length);
        foreach (string line in lines)
        {
            builder.Append(line.TrimEnd()).Append('\n');
        }

        return builder.ToString().TrimEnd('\n');
    }

    private static bool EndsWithEndOfFileMarker(byte[] file)
    {
        ReadOnlySpan<byte> tail = file.AsSpan(Math.Max(0, file.Length - 1024));
        return tail.IndexOf("%%EOF"u8) >= 0;
    }

    /// <summary>PdfPig's messages can quote the file: none of them is kept (spec 0015, AC-9).</summary>
    private sealed class SilentLog : ILog
    {
        public static readonly SilentLog Instance = new();

        public void Debug(string message)
        {
        }

        public void Debug(string message, Exception ex)
        {
        }

        public void Warn(string message)
        {
        }

        public void Error(string message)
        {
        }

        public void Error(string message, Exception ex)
        {
        }
    }
}
