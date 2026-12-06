using System.Text;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Documents;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, fix round 3: PdfPig allocates from a stream's <c>/DecodeParms</c> before any output exists — a Flate
/// predictor's row from <c>/Columns</c>, a CCITT bitmap from <c>/Columns</c> × <c>/Rows</c> — so the guard bounds the
/// parameters before the decode (review M-1); the pre-scan's own independence from the dictionary is pinned on its own
/// (VERIFY R3-F1). The systemic guard (R-06): every hostile shape of rounds 1 to 3 is asserted by the memory it may cost,
/// not only by its refusal code, and every filter PdfPig ships must have a decision in the guard.
/// </summary>
public sealed class CvExtractionRound3Tests
{
    /// <summary>What one refused reading may allocate on its thread: far below what the parameters asked for.</summary>
    private const long AllocationCeiling = 100L * 1024 * 1024;

    private const string Text = "BT /F1 10 Tf 40 800 Td (A synthetic page with words) Tj ET";

    private static CvExtraction Extract(byte[] file) => new CvTextExtractor(CvLimits.Default, new FakeTimeProvider()).Extract(file);

    /// <summary>The refusal's code and the bytes the reading allocated on this thread.</summary>
    private static (string Code, long Allocated) RefusedWithAllocation(byte[] file)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        FileRefusedException refusal = Should.Throw<FileRefusedException>(() => Extract(file));
        return (refusal.Code, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>Review M-1's shape: a 681-byte PDF whose Flate content stream has a PNG predictor row of 186,000,000 bytes (PdfPig allocated 564 MB before the fix: two rows and the padded output row).</summary>
    public static byte[] PredictorPdf(string parameters = "/Predictor 12 /Columns 186000000") =>
        HostilePdf.WithStream(HostilePdf.Zlib(Encoding.ASCII.GetBytes(Text)), $"/Filter /FlateDecode /DecodeParms << {parameters} >>");

    /// <summary>Review M-1's shape: a 646-byte PDF whose CCITT content stream asks for a bitmap of (8,000 / 8) × 381,000 bytes (PdfPig allocated 364 MB before the fix).</summary>
    public static byte[] CcittPdf(string parameters = "/Columns 8000 /Rows 381000") =>
        HostilePdf.WithStream(new byte[32], $"/Filter /CCITTFaxDecode /DecodeParms << {parameters} >>");

    [Fact]
    public void AC2_M1_a_flate_predictor_row_from_decode_parms_is_refused_before_pdfpig_allocates_it()
    {
        byte[] pdf = PredictorPdf();
        pdf.Length.ShouldBeLessThan(1024, "a file under a kilobyte");

        (string code, long allocated) = RefusedWithAllocation(pdf);

        code.ShouldBe(FileRefusedException.PdfLimits);
        allocated.ShouldBeLessThan(AllocationCeiling);
    }

    [Theory]
    [InlineData("/Predictor 2 /Columns 70000")]
    [InlineData("/Predictor 15 /Colors 32 /BitsPerComponent 16 /Columns 2000")]
    [InlineData("/Predictor 12 /Columns 1073741824 /Colors 4")]
    public void AC2_M1_a_predictor_row_over_the_row_cap_is_refused(string parameters)
    {
        RefusedWithAllocation(PredictorPdf(parameters)).Code.ShouldBe(FileRefusedException.PdfLimits);
    }

    [Fact]
    public async Task AC2_M1_a_predictor_row_of_no_bytes_is_refused_not_decoded_forever()
    {
        // PdfPig's predictor stream never advances over a row of length 0 (/Columns 0 with a TIFF predictor): it loops.
        Task<FileRefusedException> read = Task.Run(() => Should.Throw<FileRefusedException>(() => Extract(PredictorPdf("/Predictor 2 /Columns 0"))), TestContext.Current.CancellationToken);
        Task finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        finished.ShouldBe(read, "the reading finished");
        (await read).Code.ShouldBe(FileRefusedException.PdfLimits);
    }

    [Fact]
    public void AC1_M1_an_ordinary_predictor_stream_is_still_read()
    {
        // A predictor with a small row, as producers write for images and cross-reference streams: PNG "None" rows.
        byte[] text = Encoding.ASCII.GetBytes(Text);
        byte[] rows = [.. text.Chunk(8).SelectMany(row => new byte[] { 0 }.Concat(row).Concat(new byte[8 - row.Length]))];
        byte[] pdf = HostilePdf.WithStream(HostilePdf.Zlib(rows), "/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 8 >>");

        Extract(pdf).Sections.Single().Text.ShouldContain("A synthetic page with words");
    }

    [Fact]
    public void AC2_R4F2_a_predictor_in_an_indirect_decode_parms_is_accepted_within_a_bounded_allocation()
    {
        // Fix round 5 (VERIFY R4-F2): PdfPig 0.1.16 does not apply a /DecodeParms given as an indirect object, and the
        // guard reads the parameters with PdfPig's own resolver, so the two agree: the file is read without the predictor
        // and memory stays flat. A PdfPig upgrade that starts resolving it must still meet the guard's bound.
        byte[] pdf = HostilePdf.WithStream(
            HostilePdf.Zlib(Encoding.ASCII.GetBytes(Text)), "/Filter /FlateDecode /DecodeParms 6 0 R", "\n", "<< /Predictor 12 /Columns 200000000 >>");

        long before = GC.GetAllocatedBytesForCurrentThread();
        CvExtraction read = Extract(pdf);
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(AllocationCeiling);

        read.Format.ShouldBe(CvFormat.Pdf);
        read.PageCount.ShouldBe(1);
    }

    [Fact]
    public void AC2_M1_a_ccitt_content_stream_is_refused_before_pdfpig_allocates_its_bitmap()
    {
        byte[] pdf = CcittPdf();
        pdf.Length.ShouldBeLessThan(1024, "a file under a kilobyte");

        (string code, long allocated) = RefusedWithAllocation(pdf);

        code.ShouldBe(FileRefusedException.Damaged);
        allocated.ShouldBeLessThan(AllocationCeiling);
    }

    [Theory]
    [InlineData("/Filter /DCTDecode")]
    [InlineData("/Filter /JBIG2Decode")]
    [InlineData("/Filter /JPXDecode")]
    [InlineData("/Filter /CCF")]
    public void AC2_M1_an_image_filter_on_a_content_stream_is_refused(string filter)
    {
        // The text path decodes content streams, fonts and object streams; images are decoded only when asked for, so an
        // image filter that reaches the guard is never a CV's text.
        RefusedWithAllocation(HostilePdf.WithStream(new byte[32], filter)).Code.ShouldBe(FileRefusedException.Damaged);
    }

    [Fact]
    public void AC3_M1_a_scanned_page_whose_image_is_ccitt_is_still_no_text_found()
    {
        // An image XObject is never decoded on the text path, whatever its filter or parameters.
        byte[] withImage = HostilePdf.WithImage(new byte[32], "/Width 8000 /Height 381000 /BitsPerComponent 1 /ImageMask true /Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns 8000 /Rows 381000 >>");

        long before = GC.GetAllocatedBytesForCurrentThread();
        Extract(withImage).TextState.ShouldBe(CvTextState.NoTextFound);
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(AllocationCeiling);
    }

    // ---- The systemic guard (R-06): the property, not the shape ----

    /// <summary>Every hostile PDF shape of review rounds 1 to 3, by name; built inside the test, outside the measured reading.</summary>
    public static TheoryData<string> HostileShapes => [.. HostileShape.Keys];

    private static readonly Dictionary<string, Func<byte[]>> HostileShape = new()
    {
        ["r1 flate bomb"] = () => HostilePdf.WithContent(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024)), "/Filter /FlateDecode"),
        ["r1 chained flate"] = () => HostilePdf.WithContent(HostilePdf.Zlib(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024))), "/Filter [/FlateDecode /FlateDecode]"),
        ["r1 image bomb"] = () => HostilePdf.WithImage(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024))),
        ["r1 raw deflate"] = () => HostilePdf.WithContent([0x00, 0x00, .. HostilePdf.Deflate(HostilePdf.Spaces(60L * 1024 * 1024))], "/Filter /FlateDecode"),
        ["r1 deep nesting"] = () => HostilePdf.WithPageEntry(new string('[', 100_000) + new string(']', 100_000)),
        ["r2 name in a string"] = () => HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024)), "/Note (/Filter /ASCIIHexDecode) /Filter /FlateDecode"),
        ["r2 escaped name"] = () => HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024)), "/Filter /Flat#65Decode"),
        ["r2 lone CR"] = () => HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024)), "/Filter /FlateDecode", "\r"),
        ["r2 ascii85 around flate"] = () => HostilePdf.WithStream(Encoding.ASCII.GetBytes(CvExtractionRound2Tests.Ascii85(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024))) + "~>"), "/Filter [/ASCII85Decode /FlateDecode]"),
        ["r2 indirect filter"] = () => HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024)), "/Filter 6 0 R", "\n", "[/FlateDecode]"),
        ["r2 lzw"] = () => HostilePdf.WithStream(Encoding.ASCII.GetBytes(Text), "/Filter /LZWDecode"),
        ["r3 flate predictor row"] = () => PredictorPdf(),
        ["r3 predictor row overflowing int"] = () => PredictorPdf("/Predictor 12 /Columns 1073741824 /Colors 4"),
        ["r3 ccitt bitmap"] = () => CcittPdf(),
        ["r3 ccitt behind ascii hex"] = () => HostilePdf.WithStream(Encoding.ASCII.GetBytes(Convert.ToHexString(new byte[32]) + ">"), "/Filter [/ASCIIHexDecode /CCITTFaxDecode] /DecodeParms [null << /Columns 8000 /Rows 381000 >>]"),
        ["r3 predictor behind ascii hex"] = () => HostilePdf.WithStream(Encoding.ASCII.GetBytes(Convert.ToHexString(HostilePdf.Zlib(Encoding.ASCII.GetBytes(Text))) + ">"), "/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor 12 /Columns 186000000 >>]"),
    };

    [Theory]
    [MemberData(nameof(HostileShapes))]
    public void AC2_M1_every_hostile_pdf_of_rounds_1_to_3_is_refused_within_a_bounded_allocation(string shape)
    {
        byte[] pdf = HostileShape[shape]();

        (_, long allocated) = RefusedWithAllocation(pdf);

        allocated.ShouldBeLessThan(AllocationCeiling, shape);
    }

    [Fact]
    public void AC2_M1_every_filter_pdfpig_ships_has_a_decision_in_the_guard()
    {
        // A PdfPig upgrade that adds a filter fails here until the guard decides it: counted and bounded, or refused.
        string[] decided =
        [
            nameof(UglyToad.PdfPig.Filters.FlateFilter), nameof(UglyToad.PdfPig.Filters.Ascii85Filter), nameof(UglyToad.PdfPig.Filters.AsciiHexDecodeFilter),
            nameof(UglyToad.PdfPig.Filters.LzwFilter), nameof(UglyToad.PdfPig.Filters.RunLengthFilter), nameof(UglyToad.PdfPig.Filters.CcittFaxDecodeFilter),
            nameof(UglyToad.PdfPig.Filters.DctDecodeFilter), nameof(UglyToad.PdfPig.Filters.Jbig2DecodeFilter), nameof(UglyToad.PdfPig.Filters.JpxDecodeFilter),
        ];

        typeof(UglyToad.PdfPig.Filters.IFilter).Assembly.GetTypes()
            .Where(t => typeof(UglyToad.PdfPig.Filters.IFilter).IsAssignableFrom(t) && t is { IsInterface: false, IsAbstract: false })
            .Select(t => t.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(decided.Order(StringComparer.Ordinal));
    }

    // ---- VERIFY R3-F1: the pre-scan on its own ----

    [Theory]
    [InlineData("/Filter /Flat#65Decode")]
    [InlineData("/F#69lter /FlateDecode")]
    [InlineData("/DecodeParms << /Filter /ASCIIHexDecode >> /Filter /FlateDecode")]
    [InlineData("")]
    public void AC2_R3F1_the_scan_alone_refuses_a_bomb_whatever_the_dictionary_says(string dictionary)
    {
        byte[] pdf = HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Spaces(60L * 1024 * 1024)), dictionary);

        // Called directly, without PdfPig and its guard: the first layer holds by itself.
        Should.Throw<FileRefusedException>(() => PdfStreamScan.Check(pdf, CvLimits.Default, new CvReadDeadline(new FakeTimeProvider(), CvLimits.Default.ReadTimeLimit)))
            .Code.ShouldBe(FileRefusedException.PdfLimits);
    }
}
