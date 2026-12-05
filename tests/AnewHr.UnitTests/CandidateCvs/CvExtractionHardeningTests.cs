using System.IO.Compression;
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
/// Spec 0015, fix round 1: DOCX table rows keep a label beside its value (review H-1, VERIFY F2); DOCX parts that make Word
/// fetch or run something are refused (review L-2); the archive's streaming count is proven on its own (VERIFY F8); PDF
/// streams are inflated under a budget and nesting is limited before PdfPig reads the file (review M-1, I-1).
/// </summary>
public sealed class CvExtractionHardeningTests
{
    private static CvExtraction Extract(byte[] file, CvLimits? limits = null) =>
        new CvTextExtractor(limits ?? CvLimits.Default, new FakeTimeProvider()).Extract(file);

    private static void Refused(byte[] file, string code, CvLimits? limits = null) =>
        Should.Throw<FileRefusedException>(() => Extract(file, limits)).Code.ShouldBe(code);

    // ---- DOCX tables (H-1, F2) ----

    [Fact]
    public void AC4_F2_a_table_row_whose_cells_hold_one_line_each_is_one_line_with_its_cells_joined_by_tabs()
    {
        string text = Extract(SyntheticLeakCvs.TurkishTableDocx()).Sections.Single().Text;

        text.Split('\n').ShouldContain("Doğum Tarihi\t01.02.1990");
        text.Split('\n').ShouldContain($"TC Kimlik No\t{SyntheticLeakCvs.NationalId}");
        text.Split('\n').ShouldContain("Kişisel Bilgiler");
    }

    [Fact]
    public void AC4_a_layout_table_row_with_several_lines_in_a_cell_gives_each_cells_lines_in_turn()
    {
        byte[] docx = SyntheticDocx.Build(new DocxContent
        {
            Paragraphs = ["Synthetic CV with a sidebar layout and plenty of words"],
            LayoutTable = [[["Doğum Tarihi", "01.02.1990", "Cinsiyet", "Kadın"], ["DENEYİM", "Mavi Liman Lojistik A.Ş. (2019 – 2024)"]]],
        });

        Extract(docx).Sections.Single().Text.Split('\n').ShouldBe(
        [
            "Synthetic CV with a sidebar layout and plenty of words",
            "Doğum Tarihi", "01.02.1990", "Cinsiyet", "Kadın",
            "DENEYİM", "Mavi Liman Lojistik A.Ş. (2019 – 2024)",
        ]);
    }

    // ---- DOCX parts that fetch or run (L-2) ----

    public static TheoryData<string> ExternalActiveTypes => new()
    {
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/attachedTemplate",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/subDocument",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/frame",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/aFChunk",
    };

    [Theory]
    [MemberData(nameof(ExternalActiveTypes))]
    public void AC2_L2_a_docx_with_an_external_template_object_subdocument_frame_or_chunk_is_refused_as_macros(string type)
    {
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = [SyntheticCvs.DistinctivePhrase + " and more words here"], Relationships = [(type, "http://localhost:9/never-fetched.dotm", true)] }), FileRefusedException.Macros);
    }

    [Fact]
    public void AC2_L2_a_docx_with_activex_parts_is_refused_as_macros()
    {
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = ["Synthetic CV"], Extra = [("word/activeX/activeX1.xml", "<ax/>"u8.ToArray())] }), FileRefusedException.Macros);
    }

    [Fact]
    public void AC2_L2_a_word_template_is_not_a_docx_and_internal_links_are_still_read()
    {
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = ["Synthetic CV"], MainContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml" }), FileRefusedException.UnsupportedFormat);

        byte[] linked = SyntheticDocx.Build(new DocxContent
        {
            Paragraphs = ["A synthetic CV with an ordinary hyperlink relationship and enough words."],
            Relationships = [("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.test/", true)],
        });
        Extract(linked).TextState.ShouldBe(CvTextState.TextRead);
    }

    // ---- The archive's streaming count (F8) ----

    /// <summary>An unpacking stream that does not stop at the entry's declared size, as a reader other than .NET's might.</summary>
    private sealed class EndlessStream(long length) : Stream
    {
        private long _left = length;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = (int)Math.Min(count, _left);
            Array.Fill(buffer, (byte)' ', offset, n);
            _left -= n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void AC2_F8_the_streaming_count_refuses_an_entry_that_unpacks_past_the_archive_budget_whatever_its_header_says()
    {
        // The header said 100 bytes (so the declared check passed); the stream gives 26 MB, within the entry's ratio limit.
        var budget = new DocxCvReader.UnpackBudget(CvLimits.Default);

        Should.Throw<FileRefusedException>(() => DocxCvReader.ReadCounted(new EndlessStream(26L * 1024 * 1024), entryLimit: long.MaxValue, budget))
            .Code.ShouldBe(FileRefusedException.ArchiveLimits);
    }

    [Fact]
    public void AC2_F8_the_streaming_count_refuses_an_entry_that_unpacks_past_its_ratio_whatever_its_header_says()
    {
        var budget = new DocxCvReader.UnpackBudget(CvLimits.Default);

        Should.Throw<FileRefusedException>(() => DocxCvReader.ReadCounted(new EndlessStream(100_001), entryLimit: 100_000, budget))
            .Code.ShouldBe(FileRefusedException.ArchiveLimits);
        DocxCvReader.ReadCounted(new EndlessStream(100_000), entryLimit: 100_000, new DocxCvReader.UnpackBudget(CvLimits.Default)).Length.ShouldBe(100_000);
    }

    [Fact]
    public void AC2_F8_dotnet_s_zip_reader_stops_an_entry_at_its_declared_size_so_a_header_that_lies_low_reads_as_damaged()
    {
        // Measured in fix round 1: the base library's entry stream ends at the declared size, so the lie truncates the
        // document part (damaged XML) instead of expanding it; the streaming count above does not rely on that.
        string sparse = string.Create(26 * 1024 * 1024, 0, (chars, _) =>
        {
            chars.Fill(' ');
            for (int i = 0; i < chars.Length; i += 64)
            {
                chars[i] = (char)('a' + (i / 64 % 26));
            }
        });
        byte[] lying = SyntheticDocx.WithDeclaredSizes(SyntheticDocx.Paragraphs(sparse), declared: 100);

        Refused(lying, FileRefusedException.Damaged);
    }

    // ---- PDF streams and nesting (M-1, I-1) ----

    [Fact]
    public void AC2_M1_a_pdf_whose_stream_inflates_past_50_MB_is_refused_before_pdfpig_reads_it()
    {
        byte[] bomb = HostilePdf.WithContent(HostilePdf.Zlib(Spaces(60L * 1024 * 1024)), "/Filter /FlateDecode");
        bomb.Length.ShouldBeLessThan(200 * 1024, "a small file");

        Refused(bomb, FileRefusedException.ArchiveLimits);
    }

    [Fact]
    public void AC2_M1_chained_flate_filters_and_flate_images_are_counted_too()
    {
        byte[] twice = HostilePdf.WithContent(HostilePdf.Zlib(HostilePdf.Zlib(Spaces(60L * 1024 * 1024))), "/Filter [/FlateDecode /FlateDecode]");
        byte[] image = HostilePdf.WithImage(HostilePdf.Zlib(Spaces(60L * 1024 * 1024)));

        Refused(twice, FileRefusedException.ArchiveLimits);
        Refused(image, FileRefusedException.ArchiveLimits);
    }

    [Fact]
    public void AC2_M1_a_raw_deflate_stream_behind_a_false_zlib_header_is_counted_as_pdfpig_reads_it()
    {
        byte[] raw = HostilePdf.Deflate(Spaces(60L * 1024 * 1024));

        Refused(HostilePdf.WithContent([0x00, 0x00, .. raw], "/Filter /FlateDecode"), FileRefusedException.ArchiveLimits);
    }

    [Theory]
    [InlineData("/Filter /LZWDecode")]
    [InlineData("/Filter /RunLengthDecode")]
    [InlineData("/Filter [/ASCII85Decode /FlateDecode]")]
    [InlineData("/Filter 9 0 R")]
    public void AC2_M1_a_stream_whose_expansion_cannot_be_measured_is_refused_as_damaged(string filter)
    {
        Refused(HostilePdf.WithContent("BT /F1 10 Tf 40 800 Td (x) Tj ET"u8.ToArray(), filter), FileRefusedException.Damaged);
    }

    [Fact]
    public void AC2_M1_objects_nested_deeper_than_100_are_refused_and_100_are_read()
    {
        Refused(HostilePdf.WithPageEntry(new string('[', 101) + new string(']', 101)), FileRefusedException.Damaged);
        Refused(HostilePdf.WithPageEntry(string.Concat(Enumerable.Repeat("<< /A ", 101)) + "1" + string.Concat(Enumerable.Repeat(" >>", 101))), FileRefusedException.Damaged);

        // The page dictionary itself is one level: 99 arrays inside it make 100.
        Extract(HostilePdf.WithPageEntry(new string('[', 99) + new string(']', 99))).Format.ShouldBe(CvFormat.Pdf);
    }

    [Fact]
    public void AC1_M1_an_ordinary_flate_pdf_within_the_budget_is_read()
    {
        byte[] content = Encoding.ASCII.GetBytes("BT /F1 10 Tf 40 800 Td (" + string.Join(' ', Enumerable.Repeat("Synthetic evidence words", 4)) + ") Tj ET");
        CvExtraction read = Extract(HostilePdf.WithContent(HostilePdf.Zlib(content), "/Filter /FlateDecode"));

        read.TextState.ShouldBe(CvTextState.TextRead);
        read.Sections.Single().Text.ShouldContain("Synthetic evidence words");
    }

    [Fact]
    public void AC1_M1_the_budget_is_a_limit_of_its_own_a_test_can_lower()
    {
        byte[] pdf = HostilePdf.WithContent(HostilePdf.Zlib(Spaces(2 * 1024 * 1024)), "/Filter /FlateDecode");

        Extract(pdf).Format.ShouldBe(CvFormat.Pdf);
        Refused(pdf, FileRefusedException.ArchiveLimits, CvLimits.Default with { MaxPdfInflatedBytes = 1024 * 1024 });
    }

    private static byte[] Spaces(long count)
    {
        byte[] bytes = new byte[count];
        Array.Fill(bytes, (byte)' ');
        return bytes;
    }

    /// <summary>One-page PDFs with a chosen content stream, an image or an extra page entry (synthetic, built in the test).</summary>
    private static class HostilePdf
    {
        public static byte[] Zlib(byte[] data)
        {
            using var output = new MemoryStream();
            using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                zlib.Write(data);
            }

            return output.ToArray();
        }

        public static byte[] Deflate(byte[] data)
        {
            using var output = new MemoryStream();
            using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                deflate.Write(data);
            }

            return output.ToArray();
        }

        public static byte[] WithContent(byte[] content, string filter) => Build(content, filter, pageEntry: null, image: null);

        public static byte[] WithImage(byte[] flateImage) =>
            Build(Encoding.ASCII.GetBytes("BT /F1 10 Tf 40 800 Td (A synthetic page with one picture on it and words) Tj ET q 100 0 0 100 50 50 cm /Im1 Do Q"), filter: string.Empty, pageEntry: null, image: flateImage);

        public static byte[] WithPageEntry(string value) =>
            Build(Encoding.ASCII.GetBytes("BT /F1 10 Tf 40 800 Td (A synthetic page whose dictionary nests an entry) Tj ET"), filter: string.Empty, pageEntry: value, image: null);

        private static byte[] Build(byte[] content, string filter, string? pageEntry, byte[]? image)
        {
            string resources = image is null ? "/Font << /F1 5 0 R >>" : "/Font << /F1 5 0 R >> /XObject << /Im1 6 0 R >>";
            var objects = new List<byte[]>
            {
                Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
                Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
                Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << {resources} >> /Contents 4 0 R{(pageEntry is null ? string.Empty : " /X " + pageEntry)} >>"),
                Join(Ascii($"<< {filter} /Length {content.Length} >>\nstream\n"), content, Ascii("\nendstream")),
                Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            };
            if (image is not null)
            {
                objects.Add(Join(Ascii($"<< /Type /XObject /Subtype /Image /Width 4096 /Height 4096 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode /Length {image.Length} >>\nstream\n"), image, Ascii("\nendstream")));
            }

            using var output = new MemoryStream();
            output.Write(Ascii("%PDF-1.4\n"));
            var offsets = new List<long>();
            for (int i = 0; i < objects.Count; i++)
            {
                offsets.Add(output.Position);
                output.Write(Ascii($"{i + 1} 0 obj\n"));
                output.Write(objects[i]);
                output.Write(Ascii("\nendobj\n"));
            }

            long xref = output.Position;
            var table = new StringBuilder($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
            foreach (long offset in offsets)
            {
                table.Append($"{offset:D10} 00000 n \n");
            }

            table.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            output.Write(Ascii(table.ToString()));
            return output.ToArray();
        }

        private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

        private static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(p => p)];
    }
}
