using System.IO.Compression;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokens;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// The filters PdfPig decodes through while reading a CV (spec 0015, fix round 2, review M-1): PdfPig resolves the filter
/// names itself — escapes, indirect objects, arrays — and asks this provider, so what the pre-scan (<see cref="PdfStreamScan"/>)
/// cannot see from the bytes is decided here. Flate is inflated and counted before PdfPig inflates it (one decode at most
/// <see cref="CvLimits.MaxPdfInflatedBytes"/>, the whole reading at most four times that: PdfPig may decode a stream again);
/// every other filter's output is counted after it. LZW and run-length, whose expansion is not measured, are refused, and
/// so is a filter PdfPig does not know. The first refusal is kept, since PdfPig may swallow an exception thrown inside a
/// decode; the reader asks <see cref="Refusal"/> after opening and after every page.
/// </summary>
internal sealed class PdfDecodeGuard : IFilterProvider
{
    private readonly State _state;
    private readonly Lookup _filters;

    private PdfDecodeGuard(State state, Dictionary<string, IFilter> filters)
    {
        _state = state;
        _filters = new Lookup(filters);
    }

    /// <summary>The code of the first refusal, if any.</summary>
    public string? Refusal => _state.Refusal;

    public static PdfDecodeGuard For(CvLimits limits)
    {
        var guard = new State(limits);
        var filters = new Dictionary<string, IFilter>(StringComparer.Ordinal);
        IFilter flate = new FlateFilter(), ascii85 = new Ascii85Filter(), hex = new AsciiHexDecodeFilter(), fax = new CcittFaxDecodeFilter();
        IFilter dct = new DctDecodeFilter(), jbig2 = new Jbig2DecodeFilter(), jpx = new JpxDecodeFilter();
        foreach ((string[] names, IFilter filter) in new (string[], IFilter)[]
        {
            (["FlateDecode", "Fl"], new Counted(guard, flate, inflateFirst: true)),
            (["ASCII85Decode", "A85"], new Counted(guard, ascii85, inflateFirst: false)),
            (["ASCIIHexDecode", "AHx"], new Counted(guard, hex, inflateFirst: false)),
            (["CCITTFaxDecode", "CCF"], new Counted(guard, fax, inflateFirst: false)),
            (["DCTDecode", "DCT"], dct),
            (["JBIG2Decode"], jbig2),
            (["JPXDecode"], jpx),
            (["LZWDecode", "LZW", "RunLengthDecode", "RL"], new Refused(guard)),
        })
        {
            foreach (string name in names)
            {
                filters[name] = filter;
            }
        }

        return new PdfDecodeGuard(guard, filters);
    }

    public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary)
    {
        try
        {
            return _filters.GetFilters(dictionary);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A filter name PdfPig cannot map (an empty or unknown name): the stream cannot be read as the file says.
            throw _state.Refuse(FileRefusedException.Damaged);
        }
    }

    public IReadOnlyList<IFilter> GetNamedFilters(IReadOnlyList<NameToken> names)
    {
        try
        {
            return _filters.GetNamedFilters(names);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw _state.Refuse(FileRefusedException.Damaged);
        }
    }

    public IReadOnlyList<IFilter> GetAllFilters() => _filters.GetAllFilters();

    /// <summary>PdfPig's name lookup over the guarded filters.</summary>
    private sealed class Lookup(IReadOnlyDictionary<string, IFilter> filters) : BaseFilterProvider(filters);

    /// <summary>What one reading has decoded so far, and its first refusal.</summary>
    private sealed class State(CvLimits limits)
    {
        private long _left = 4 * limits.MaxPdfInflatedBytes;

        public CvLimits Limits { get; } = limits;

        public string? Refusal { get; private set; }

        public FileRefusedException Refuse(string code)
        {
            Refusal ??= code;
            return new FileRefusedException(code);
        }

        public void Spend(long bytes)
        {
            _left -= bytes;
            if (_left < 0 || bytes > Limits.MaxPdfInflatedBytes)
            {
                throw Refuse(FileRefusedException.PdfLimits);
            }
        }
    }

    /// <summary>A filter whose output counts against the guard; Flate is inflated into nothing first, under the limit.</summary>
    private sealed class Counted(State guard, IFilter inner, bool inflateFirst) : IFilter
    {
        public bool IsSupported => inner.IsSupported;

        public Memory<byte> Decode(Memory<byte> input, DictionaryToken streamDictionary, IFilterProvider filterProvider, int filterIndex)
        {
            if (guard.Refusal is { } refusal)
            {
                throw new FileRefusedException(refusal);
            }

            if (inflateFirst)
            {
                long inflated = Inflated(input, guard.Limits.MaxPdfInflatedBytes);
                guard.Spend(inflated);
            }

            Memory<byte> output = inner.Decode(input, streamDictionary, filterProvider, filterIndex);
            if (!inflateFirst)
            {
                guard.Spend(output.Length);
            }

            return output;
        }

        /// <summary>How many bytes the data inflates to, as PdfPig reads Flate (two header bytes skipped), stopping past the limit.</summary>
        private static long Inflated(Memory<byte> input, long limit)
        {
            if (input.Length <= 2)
            {
                return 0;
            }

            byte[] data = input[2..].ToArray();
            long inflated = 0;
            byte[] buffer = new byte[81920];
            try
            {
                using var deflate = new DeflateStream(new MemoryStream(data, writable: false), CompressionMode.Decompress);
                int read;
                while ((read = deflate.Read(buffer, 0, buffer.Length)) > 0)
                {
                    inflated += read;
                    if (inflated > limit)
                    {
                        break;
                    }
                }
            }
            catch (InvalidDataException)
            {
                // What came out is what PdfPig gets too.
            }

            return inflated;
        }
    }

    /// <summary>LZW and run-length: refused (their expansion is not measured; a CV does not need them).</summary>
    private sealed class Refused(State guard) : IFilter
    {
        public bool IsSupported => true;

        public Memory<byte> Decode(Memory<byte> input, DictionaryToken streamDictionary, IFilterProvider filterProvider, int filterIndex) =>
            throw guard.Refuse(FileRefusedException.Damaged);
    }
}
