using System.IO.Compression;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Util;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// The filters PdfPig decodes through while reading a CV (spec 0015, fix round 2, review M-1): PdfPig resolves the filter
/// names itself — escapes, indirect objects, arrays — and asks this provider, so what the pre-scan (<see cref="PdfStreamScan"/>)
/// cannot see from the bytes is decided here. Flate is inflated and counted before PdfPig inflates it (one decode at most
/// <see cref="CvLimits.MaxPdfInflatedBytes"/>, the whole reading at most four times that: PdfPig may decode a stream again);
/// ASCII85 and hex output is counted after the decode. But PdfPig allocates from a stream's <c>/DecodeParms</c> before
/// any output exists (fix round 3, review M-1: a 681-byte file made it allocate 564 MB for a Flate predictor row, a
/// 646-byte file 364 MB for a CCITT bitmap), so parameters are bounded before the decode: a Flate predictor's row
/// (<c>/Columns</c> × <c>/Colors</c> × <c>/BitsPerComponent</c>, read as PdfPig reads them) must hold between one byte
/// and <see cref="MaxPredictorRowBytes"/> and fit the budget left (a row of no bytes made PdfPig loop forever), and Flate's
/// output beyond what it inflated (the last row's padding) is counted too. LZW and run-length (expansion not measured),
/// CCITT, JBIG2, DCT and JPX (image codecs: the text path decodes content streams, fonts and object streams, never an
/// image — an image is decoded only when asked for) are refused as <c>cvs.damaged</c> when PdfPig decodes them, and so is
/// a filter PdfPig does not know. The first refusal is kept, since PdfPig may swallow an exception thrown inside a
/// decode; the reader asks <see cref="Refusal"/> after opening and after every page.
/// </summary>
internal sealed class PdfDecodeGuard : IFilterProvider
{
    /// <summary>
    /// The longest Flate predictor row decoded (64 KB: 16,384 RGBA pixels; a cross-reference stream's row is a few bytes).
    /// PdfPig holds two rows and pads the output to a whole row, all before any output is counted.
    /// </summary>
    internal const long MaxPredictorRowBytes = 64 * 1024;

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
        IFilter flate = new FlateFilter(), ascii85 = new Ascii85Filter(), hex = new AsciiHexDecodeFilter();
        foreach ((string[] names, IFilter filter) in new (string[], IFilter)[]
        {
            (["FlateDecode", "Fl"], new Counted(guard, flate, inflateFirst: true)),
            (["ASCII85Decode", "A85"], new Counted(guard, ascii85, inflateFirst: false)),
            (["ASCIIHexDecode", "AHx"], new Counted(guard, hex, inflateFirst: false)),
            (["LZWDecode", "LZW"], new Refused(guard, new LzwFilter())),
            (["RunLengthDecode", "RL"], new Refused(guard, new RunLengthFilter())),

            // Image codecs: PdfPig's CCITT filter allocates /Columns × /Rows before reading a byte (review M-1 of round 3);
            // DCT, JBIG2 and JPX are not supported by PdfPig (it would throw). An image keeps its codec's IsSupported, so a
            // picture's lazy bytes stay as PdfPig made them; none is decoded on the text path.
            (["CCITTFaxDecode", "CCF"], new Refused(guard, new CcittFaxDecodeFilter())),
            (["DCTDecode", "DCT"], new Refused(guard, new DctDecodeFilter())),
            (["JBIG2Decode"], new Refused(guard, new Jbig2DecodeFilter())),
            (["JPXDecode"], new Refused(guard, new JpxDecodeFilter())),
        })
        {
            foreach (string name in names)
            {
                filters[name] = filter;
            }
        }

        return new PdfDecodeGuard(guard, filters);
    }

    /// <summary>
    /// What this guard registered: each filter name and the PdfPig filter it decides for (fix round 4, review I-1: the
    /// tripwire test compares this with PdfPig's own registry, not with a list written in the test).
    /// </summary>
    internal IReadOnlyDictionary<string, IFilter> Decisions =>
        _filters.Registered.ToDictionary(r => r.Key, r => ((IDecision)r.Value).PdfPigFilter, StringComparer.Ordinal);

    /// <summary>A guard's filter: the PdfPig filter it counts or refuses.</summary>
    private interface IDecision
    {
        IFilter PdfPigFilter { get; }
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
    private sealed class Lookup(IReadOnlyDictionary<string, IFilter> filters) : BaseFilterProvider(filters)
    {
        public IReadOnlyDictionary<string, IFilter> Registered => FilterInstances;
    }

    /// <summary>What one reading has decoded so far, and its first refusal.</summary>
    private sealed class State(CvLimits limits)
    {
        private long _left = 4 * limits.MaxPdfInflatedBytes;

        public CvLimits Limits { get; } = limits;

        /// <summary>What the reading may still decode.</summary>
        public long Left => _left;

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

    /// <summary>
    /// A filter whose output counts against the guard; Flate's parameters are bounded and its data inflated into nothing
    /// first, under the limit, and what its predictor adds is counted after.
    /// </summary>
    private sealed class Counted(State guard, IFilter inner, bool inflateFirst) : IFilter, IDecision
    {
        public IFilter PdfPigFilter => inner;

        public bool IsSupported => inner.IsSupported;

        public Memory<byte> Decode(Memory<byte> input, DictionaryToken streamDictionary, IFilterProvider filterProvider, int filterIndex)
        {
            if (guard.Refusal is { } refusal)
            {
                throw new FileRefusedException(refusal);
            }

            long inflated = 0;
            if (inflateFirst)
            {
                BoundPredictor(DecodeParameterResolver.GetFilterParameters(streamDictionary, filterIndex));
                inflated = Inflated(input, guard.Limits.MaxPdfInflatedBytes);
                guard.Spend(inflated);
            }

            Memory<byte> output = inner.Decode(input, streamDictionary, filterProvider, filterIndex);
            guard.Spend(Math.Max(0, output.Length - inflated));
            return output;
        }

        /// <summary>
        /// A Flate predictor's row as PdfPig sizes it (<c>FlateFilter</c>: a predictor over 1 wraps the output in rows of
        /// (<c>/Columns</c> × min(<c>/Colors</c>, 32) × <c>/BitsPerComponent</c> + 7) / 8 bytes), refused before PdfPig
        /// allocates it when it is empty, past <see cref="MaxPredictorRowBytes"/>, or past what is left to decode.
        /// </summary>
        private void BoundPredictor(DictionaryToken parameters)
        {
            if (parameters.GetIntOrDefault(NameToken.Predictor, -1) <= 1)
            {
                return;
            }

            long colors = Math.Min(parameters.GetIntOrDefault(NameToken.Colors, 1), 32);
            long bitsPerComponent = parameters.GetIntOrDefault(NameToken.BitsPerComponent, 8);
            long columns = parameters.GetIntOrDefault(NameToken.Columns, 1);
            long row = ((columns * colors * bitsPerComponent) + 7) / 8;
            if (colors < 1 || bitsPerComponent < 1 || columns < 1 || row < 1 || row > MaxPredictorRowBytes || 3 * row > guard.Left)
            {
                throw guard.Refuse(FileRefusedException.PdfLimits);
            }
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

    /// <summary>
    /// LZW and run-length (their expansion is not measured), and the image codecs (never a CV's text): refused when PdfPig
    /// decodes them. <c>IsSupported</c> is what <paramref name="pdfPig"/>, PdfPig's own filter, says, so an image's bytes stay lazy as before.
    /// </summary>
    private sealed class Refused(State guard, IFilter pdfPig) : IFilter, IDecision
    {
        public IFilter PdfPigFilter => pdfPig;

        public bool IsSupported => pdfPig.IsSupported;

        public Memory<byte> Decode(Memory<byte> input, DictionaryToken streamDictionary, IFilterProvider filterProvider, int filterIndex) =>
            throw guard.Refuse(FileRefusedException.Damaged);
    }
}
