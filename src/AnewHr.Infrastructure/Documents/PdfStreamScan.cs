using System.IO.Compression;
using System.Text;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// Checks a PDF before PdfPig parses it (spec 0015, review M-1 of rounds 1 and 2): PdfPig has no limit on what a stream
/// decompresses to, so a 1 MB file of compressed spaces became 1 GB in memory. The scan trusts no dictionary text (round
/// 1 read <c>/Filter</c>, which a string, a <c>/DecodeParms</c> entry, a <c>#xx</c> escape or a carriage return hid):
/// <list type="bullet">
/// <item>the data after every <c>stream</c> keyword followed by an end of line (CR LF, LF or CR) is inflated as zlib
/// (two header bytes skipped, as PdfPig reads Flate) and as raw deflate, layer after layer while it still inflates, and
/// every byte that comes out counts against one budget for the whole file (<see cref="CvLimits.MaxPdfInflatedBytes"/>);
/// data that is not deflate fails within its first bytes;</item>
/// <item>past the budget, past <see cref="MaxStreamKeywords"/> keywords, or past a read of the file's bytes that is no
/// longer linear (<see cref="InputFactor"/>), the file is refused as <c>cvs.pdf-limits</c>;</item>
/// <item>objects outside stream data are read as tokens — strings, names (with <c>#xx</c> escapes), comments — and
/// dictionaries and arrays nested deeper than <see cref="CvLimits.MaxPdfNestingDepth"/> are refused as
/// <c>cvs.damaged</c>; an <c>/Encrypt</c> entry is reported, so an encrypted PDF is refused (spec Revision 1).</item>
/// </list>
/// What the scan cannot see — a filter other than Flate, a bomb inside another filter — is guarded where PdfPig decodes
/// (<see cref="PdfDecodeGuard"/>). Residual (<c>docs/security.md</c>, File uploads): objects inside compressed object
/// streams are not walked for nesting.
/// </summary>
internal static class PdfStreamScan
{
    /// <summary>More <c>stream</c> keywords than a CV of 20 pages holds by far: past it the file is refused, not measured.</summary>
    internal const int MaxStreamKeywords = 10_000;

    /// <summary>All attempts together may read the file's bytes at most this many times over (plus one megabyte).</summary>
    internal const int InputFactor = 32;

    /// <summary>Deflate data is fed in pieces this small, so data that is not deflate costs only its first bytes.</summary>
    private const int Piece = 64;

    /// <summary>Layers inflated in turn at most (a chain of Flate filters).</summary>
    private const int MaxLayers = 4;

    private static readonly byte[] StreamKeyword = "stream"u8.ToArray();
    private static readonly byte[] EndStreamKeyword = "endstream"u8.ToArray();

    /// <summary>Whether the PDF is encrypted; throws a refusal for a file past a limit.</summary>
    public static bool Check(byte[] file, CvLimits limits, CvReadDeadline deadline)
    {
        bool encrypted = Structure(file, limits.MaxPdfNestingDepth, deadline);
        var budget = new Budget(limits.MaxPdfInflatedBytes, (InputFactor * (long)file.Length) + (1024 * 1024));
        int keywords = 0;
        int from = 0;
        while (from < file.Length)
        {
            int at = file.AsSpan(from).IndexOf(StreamKeyword);
            if (at < 0)
            {
                break;
            }

            at += from;
            from = at + StreamKeyword.Length;
            if (at >= 3 && file.AsSpan(at - 3, 3).SequenceEqual("end"u8))
            {
                continue;
            }

            int data = DataStart(file, from);
            if (data < 0)
            {
                continue;
            }

            if (++keywords > MaxStreamKeywords)
            {
                throw new FileRefusedException(FileRefusedException.PdfLimits);
            }

            deadline.Check();
            Measure(file, data, budget, deadline);
        }

        return encrypted;
    }

    /// <summary>Where the data starts after the keyword: after CR LF, LF or CR (spaces or tabs before it tolerated); -1 when no end of line follows.</summary>
    private static int DataStart(byte[] file, int afterKeyword)
    {
        int i = afterKeyword;
        while (i < file.Length && i - afterKeyword < 16 && file[i] is (byte)' ' or (byte)'\t')
        {
            i++;
        }

        if (i >= file.Length || file[i] is not ((byte)'\r' or (byte)'\n'))
        {
            return -1;
        }

        return file[i] == '\r' && i + 1 < file.Length && file[i + 1] == '\n' ? i + 2 : i + 1;
    }

    /// <summary>
    /// Inflates the data at <paramref name="start"/> as zlib and as raw deflate, then what came out again, layer by layer
    /// while a layer still gives bytes; every byte counts against the budget.
    /// </summary>
    private static void Measure(byte[] file, int start, Budget budget, CvReadDeadline deadline)
    {
        foreach (bool zlib in (ReadOnlySpan<bool>)[true, false])
        {
            var layers = new List<bool> { zlib };
            while (layers.Count <= MaxLayers)
            {
                long produced = Drain(() => Open(file, start, layers, budget), budget, deadline);
                if (produced == 0 || layers.Count == MaxLayers)
                {
                    break;
                }

                // The next layer: whichever reading of the output inflates (zlib first, as PdfPig).
                if (Drain(() => Open(file, start, [.. layers, true], budget), budget, deadline, probe: true) > 0)
                {
                    layers.Add(true);
                }
                else if (Drain(() => Open(file, start, [.. layers, false], budget), budget, deadline, probe: true) > 0)
                {
                    layers.Add(false);
                }
                else
                {
                    break;
                }
            }
        }
    }

    /// <summary>The innermost layer's output over the file's data, each layer zlib (header skipped) or raw deflate.</summary>
    private static Stream Open(byte[] file, int start, IReadOnlyList<bool> layers, Budget budget)
    {
        Stream stream = new Pieces(new MemoryStream(file, start, file.Length - start, writable: false), budget);
        foreach (bool zlib in layers)
        {
            if (zlib)
            {
                stream.ReadByte();
                stream.ReadByte();
            }

            stream = new DeflateStream(stream, CompressionMode.Decompress);
        }

        return stream;
    }

    /// <summary>
    /// Reads a layer to its end into nothing. A probe only asks whether a further layer inflates at all (one read, not
    /// counted); otherwise the bytes of the outermost new layer count against the budget.
    /// </summary>
    private static long Drain(Func<Stream> open, Budget budget, CvReadDeadline deadline, bool probe = false)
    {
        long produced = 0;
        byte[] buffer = new byte[81920];
        Stream? stream = null;
        try
        {
            stream = open();
            int read;
            while ((read = stream.Read(buffer, 0, probe ? Piece : buffer.Length)) > 0)
            {
                produced += read;
                if (probe)
                {
                    break;
                }

                budget.Spend(read);
                deadline.Check();
            }
        }
        catch (InvalidDataException)
        {
            // Not (or no longer) deflate data: what came out is counted, the rest is not a stream PdfPig inflates.
        }
        finally
        {
            stream?.Dispose();
        }

        return produced;
    }

    /// <summary>
    /// The deepest nesting of dictionaries and arrays outside strings, names, comments and stream data, read as tokens
    /// (review I-2: a name or a string holding the word <c>stream</c> no longer hides what follows); whether an
    /// <c>/Encrypt</c> entry is present (names compared after their <c>#xx</c> escapes).
    /// </summary>
    private static bool Structure(byte[] file, int maxDepth, CvReadDeadline deadline)
    {
        bool encrypted = false;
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
                    int close = file.AsSpan(i).IndexOf((byte)'>');
                    i = close < 0 ? file.Length : i + close + 1;
                    continue;
                case (byte)'[':
                    depth++;
                    i++;
                    break;
                case (byte)']':
                    depth = Math.Max(0, depth - 1);
                    i++;
                    continue;
                case (byte)'/':
                    int nameEnd = RegularEnd(file, i + 1);
                    encrypted |= Name(file, i + 1, nameEnd) == "Encrypt";
                    i = nameEnd;
                    continue;
                default:
                    if (IsWhiteSpace(b) || IsDelimiter(b))
                    {
                        i++;
                        continue;
                    }

                    int tokenEnd = RegularEnd(file, i);
                    if (file.AsSpan(i, tokenEnd - i).SequenceEqual(StreamKeyword) && DataStart(file, tokenEnd) is var data and >= 0)
                    {
                        // A stream's data is not structure: skip to its end keyword.
                        int end = file.AsSpan(data).IndexOf(EndStreamKeyword);
                        i = end < 0 ? file.Length : data + end + EndStreamKeyword.Length;
                    }
                    else
                    {
                        i = tokenEnd;
                    }

                    continue;
            }

            if (depth > maxDepth)
            {
                throw new FileRefusedException(FileRefusedException.Damaged);
            }
        }

        return encrypted;
    }

    /// <summary>A name's text with its <c>#xx</c> escapes decoded.</summary>
    private static string Name(byte[] file, int start, int end)
    {
        var name = new StringBuilder(end - start);
        for (int i = start; i < end; i++)
        {
            if (file[i] == '#' && i + 2 < end && IsHex(file[i + 1]) && IsHex(file[i + 2]))
            {
                name.Append((char)Convert.ToByte(Encoding.ASCII.GetString(file, i + 1, 2), 16));
                i += 2;
            }
            else
            {
                name.Append((char)file[i]);
            }
        }

        return name.ToString();
    }

    private static int RegularEnd(byte[] file, int start)
    {
        int i = start;
        while (i < file.Length && !IsWhiteSpace(file[i]) && !IsDelimiter(file[i]))
        {
            i++;
        }

        return i;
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

    private static bool IsHex(byte b) => b is >= (byte)'0' and <= (byte)'9' or >= (byte)'a' and <= (byte)'f' or >= (byte)'A' and <= (byte)'F';

    private static bool IsWhiteSpace(byte b) => b is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t' or (byte)'\f' or 0;

    private static bool IsDelimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    /// <summary>The bytes inflated so far and the file bytes read so far, across every attempt.</summary>
    private sealed class Budget(long inflated, long input)
    {
        private long _inflatedLeft = inflated;
        private long _inputLeft = input;

        public void Spend(int bytes)
        {
            _inflatedLeft -= bytes;
            if (_inflatedLeft < 0)
            {
                throw new FileRefusedException(FileRefusedException.PdfLimits);
            }
        }

        public void Read(int bytes)
        {
            _inputLeft -= bytes;
            if (_inputLeft < 0)
            {
                throw new FileRefusedException(FileRefusedException.PdfLimits);
            }
        }
    }

    /// <summary>The file's data handed to the inflater a few bytes at a time, every byte counted.</summary>
    private sealed class Pieces(Stream inner, Budget budget) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = inner.Read(buffer, offset, Math.Min(count, Piece));
            budget.Read(read);
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
