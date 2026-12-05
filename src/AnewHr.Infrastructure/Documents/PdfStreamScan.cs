using System.IO.Compression;
using System.Text;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// Checks a PDF before PdfPig parses it (spec 0015, fix round 1, review M-1): PdfPig has no limit on what a stream
/// decompresses to or on how deep objects nest, so a 1 MB file of compressed spaces became 1 GB in memory (measured:
/// 2.5 GB peak, 5.4 s). Every <c>FlateDecode</c> stream — chained filters included, images included — is inflated here
/// into nothing while its bytes are counted against one budget for the whole file (<see cref="CvLimits.MaxPdfInflatedBytes"/>):
/// past it the file is refused as <c>cvs.archive-limits</c>, as a DOCX past its unpacked limit. A stream whose expansion
/// cannot be measured here — an indirect filter, an LZW or run-length filter, a Flate filter after another one — is
/// refused as <c>cvs.damaged</c>. Dictionaries and arrays nested deeper than <see cref="CvLimits.MaxPdfNestingDepth"/>
/// outside streams are refused as <c>cvs.damaged</c>. Residual (<c>docs/security.md</c>, File uploads): the streams of an
/// encrypted PDF (one that opens with the empty password) do not inflate before decryption, so they are not counted;
/// objects inside compressed object streams are not walked for nesting.
/// </summary>
internal static class PdfStreamScan
{
    private static readonly byte[] StreamKeyword = "stream"u8.ToArray();
    private static readonly byte[] EndStreamKeyword = "endstream"u8.ToArray();

    public static void Check(byte[] file, CvLimits limits, CvReadDeadline deadline)
    {
        CheckNesting(file, limits.MaxPdfNestingDepth, deadline);
        long budget = limits.MaxPdfInflatedBytes;
        foreach ((int dictionaryStart, int dictionaryEnd, int dataStart) in Streams(file))
        {
            deadline.Check();
            int flates = FlateCount(Encoding.Latin1.GetString(file, dictionaryStart, dictionaryEnd - dictionaryStart));
            if (flates > 0)
            {
                budget -= Inflated(file, dataStart, flates, budget, deadline);
            }
        }
    }

    /// <summary>Each stream's dictionary (its bytes between <c>&lt;&lt;</c> and <c>&gt;&gt;</c>) and where its data starts.</summary>
    private static IEnumerable<(int DictionaryStart, int DictionaryEnd, int DataStart)> Streams(byte[] file)
    {
        int from = 0;
        while (from < file.Length)
        {
            int keyword = file.AsSpan(from).IndexOf(StreamKeyword);
            if (keyword < 0)
            {
                yield break;
            }

            keyword += from;
            from = keyword + StreamKeyword.Length;
            int data = from;
            if (data < file.Length && file[data] == '\r')
            {
                data++;
            }

            if (data >= file.Length || file[data] != '\n' || (keyword >= 3 && file.AsSpan(keyword - 3, 3).SequenceEqual("end"u8)))
            {
                continue;
            }

            int close = keyword - 1;
            while (close > 0 && IsWhiteSpace(file[close]))
            {
                close--;
            }

            if (close < 1 || file[close] != '>' || file[close - 1] != '>')
            {
                continue;
            }

            int open = DictionaryStart(file, close - 1);
            if (open >= 0)
            {
                yield return (open, close + 1, data + 1);
            }
        }
    }

    /// <summary>The start of the dictionary whose closing <c>&gt;&gt;</c> starts at <paramref name="closing"/>, by balancing.</summary>
    private static int DictionaryStart(byte[] file, int closing)
    {
        int depth = 0;
        for (int i = closing; i > 0; i--)
        {
            if (file[i] == '>' && file[i - 1] == '>')
            {
                depth++;
                i--;
            }
            else if (file[i] == '<' && file[i - 1] == '<')
            {
                depth--;
                i--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// How many <c>FlateDecode</c> filters to undo before the data is what PdfPig decodes further (0: nothing to count). A
    /// chain this scan cannot measure is refused.
    /// </summary>
    private static int FlateCount(string dictionary)
    {
        int at = dictionary.IndexOf("/Filter", StringComparison.Ordinal);
        if (at < 0)
        {
            return 0;
        }

        string value = dictionary[(at + "/Filter".Length)..].TrimStart();
        string[] names;
        if (value.StartsWith('['))
        {
            int end = value.IndexOf(']', StringComparison.Ordinal);
            names = end < 0 ? throw Damaged() : Names(value[1..end]);
        }
        else if (value.StartsWith('/'))
        {
            names = [Names(value)[0]];
        }
        else
        {
            // An indirect filter (or none readable): its expansion cannot be measured here.
            throw Damaged();
        }

        int flates = 0;
        bool other = false;
        foreach (string name in names)
        {
            switch (name)
            {
                case "FlateDecode" or "Fl":
                    if (other)
                    {
                        throw Damaged();
                    }

                    flates++;
                    break;
                case "LZWDecode" or "LZW" or "RunLengthDecode" or "RL":
                    throw Damaged();
                default:
                    other = true;
                    break;
            }
        }

        return flates;
    }

    private static string[] Names(string text) =>
        [.. text.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(n => new string([.. n.TakeWhile(c => char.IsAsciiLetterOrDigit(c))]))
            .Where(n => n.Length > 0)];

    /// <summary>Inflates one stream (its Flate filters in turn) into nothing, counting the bytes; answers how many came out.</summary>
    private static long Inflated(byte[] file, int dataStart, int flates, long budget, CvReadDeadline deadline)
    {
        Stream stream = new MemoryStream(file, dataStart, file.Length - dataStart, writable: false);
        long inflated = 0;
        byte[] buffer = new byte[81920];
        try
        {
            for (int i = 0; i < flates; i++)
            {
                // As PdfPig reads Flate: the two zlib header bytes are skipped unchecked, then raw deflate.
                stream.ReadByte();
                stream.ReadByte();
                stream = new DeflateStream(stream, CompressionMode.Decompress);
            }

            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                inflated += read;
                if (inflated > budget)
                {
                    throw new FileRefusedException(FileRefusedException.ArchiveLimits);
                }

                deadline.Check();
            }
        }
        catch (InvalidDataException)
        {
            // Not well-formed deflate (or encrypted data): what came out is counted; PdfPig decides whether the file reads.
        }
        finally
        {
            stream.Dispose();
        }

        return inflated;
    }

    /// <summary>The deepest nesting of dictionaries and arrays outside strings, comments and stream data.</summary>
    private static void CheckNesting(byte[] file, int maxDepth, CvReadDeadline deadline)
    {
        int depth = 0;
        int i = 0;
        while (i < file.Length)
        {
            if ((i & 0xFFFF) == 0)
            {
                deadline.Check();
            }

            byte b = file[i];
            switch (b)
            {
                case (byte)'%':
                    while (i < file.Length && file[i] is not ((byte)'\r' or (byte)'\n'))
                    {
                        i++;
                    }

                    continue;
                case (byte)'(':
                    i = AfterLiteralString(file, i);
                    continue;
                case (byte)'<' when i + 1 < file.Length && file[i + 1] == '<':
                    depth++;
                    i += 2;
                    break;
                case (byte)'>' when i + 1 < file.Length && file[i + 1] == '>':
                    depth = Math.Max(0, depth - 1);
                    i += 2;
                    continue;
                case (byte)'<':
                    // A hex string.
                    while (i < file.Length && file[i] != '>')
                    {
                        i++;
                    }

                    i++;
                    continue;
                case (byte)'[':
                    depth++;
                    i++;
                    break;
                case (byte)']':
                    depth = Math.Max(0, depth - 1);
                    i++;
                    continue;
                case (byte)'s' when file.AsSpan(i).StartsWith(StreamKeyword) && (i < 3 || !file.AsSpan(i - 3, 3).SequenceEqual("end"u8)):
                    int end = file.AsSpan(i).IndexOf(EndStreamKeyword);
                    i = end < 0 ? file.Length : i + end + EndStreamKeyword.Length;
                    continue;
                default:
                    i++;
                    continue;
            }

            if (depth > maxDepth)
            {
                throw Damaged();
            }
        }
    }

    private static int AfterLiteralString(byte[] file, int start)
    {
        int open = 0;
        for (int i = start; i < file.Length; i++)
        {
            switch (file[i])
            {
                case (byte)'\\':
                    i++;
                    break;
                case (byte)'(':
                    open++;
                    break;
                case (byte)')':
                    if (--open == 0)
                    {
                        return i + 1;
                    }

                    break;
            }
        }

        return file.Length;
    }

    private static bool IsWhiteSpace(byte b) => b is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t' or (byte)'\f' or 0;

    private static FileRefusedException Damaged() => new(FileRefusedException.Damaged);
}
