using System.Diagnostics;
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
/// Spec 0015, fix round 2: the PDF pre-scan no longer trusts dictionary text — every stream keyword's data is inflated
/// under the budget, layer by layer (review M-1), the scan is linear (I-4) and tokenizes names and strings (I-2), and its
/// failures are refusals (L-2); PdfPig decodes only through a guard that counts Flate and refuses LZW and run-length;
/// every encrypted PDF is refused (spec Revision 1). DOCX: every external relationship but a hyperlink, and ActiveX
/// anywhere, is refused (review L-3).
/// </summary>
public sealed class CvExtractionRound2Tests
{
    private const long Bomb = 60L * 1024 * 1024;

    private static CvExtraction Extract(byte[] file, CvLimits? limits = null) =>
        new CvTextExtractor(limits ?? CvLimits.Default, new FakeTimeProvider()).Extract(file);

    private static void Refused(byte[] file, string code, CvLimits? limits = null) =>
        Should.Throw<FileRefusedException>(() => Extract(file, limits)).Code.ShouldBe(code);

    // ---- M-1: the dictionary is not trusted ----

    public static TheoryData<string, string> BypassShapes => new()
    {
        // A filter name inside a literal string, before the real one.
        { "/Note (/Filter /ASCIIHexDecode) /Filter /FlateDecode", "\n" },

        // A /Filter key inside /DecodeParms, before the real one.
        { "/DecodeParms << /Filter /ASCIIHexDecode >> /Filter /FlateDecode", "\n" },

        // The filter name written with a #xx escape.
        { "/Filter /Flat#65Decode", "\n" },

        // A string holding "<<" inside the dictionary: balancing backwards found the wrong start.
        { "/Filter /FlateDecode /Note (<<)", "\n" },
        { "/Note (>>) /Filter /FlateDecode", "\n" },

        // The data after a carriage return alone.
        { "/Filter /FlateDecode", "\r" },
    };

    [Theory]
    [MemberData(nameof(BypassShapes))]
    public void AC2_M1_a_flate_bomb_is_refused_whatever_its_dictionary_says(string dictionary, string lineEnd)
    {
        byte[] pdf = HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Spaces(Bomb)), dictionary, lineEnd);
        pdf.Length.ShouldBeLessThan(200 * 1024, "a small file");

        Refused(pdf, FileRefusedException.PdfLimits);
    }

    [Fact]
    public void AC2_M1_a_bomb_behind_another_filter_or_an_indirect_filter_is_counted_where_pdfpig_decodes_it()
    {
        // ASCII85 around a Flate bomb: the pre-scan sees no deflate data; the guard counts it when PdfPig decodes it.
        byte[] ascii85 = Encoding.ASCII.GetBytes(Ascii85(HostilePdf.Zlib(HostilePdf.Spaces(Bomb))) + "~>");
        Refused(HostilePdf.WithStream(ascii85, "/Filter [/ASCII85Decode /FlateDecode]"), FileRefusedException.PdfLimits);

        // The filter as an indirect object: the pre-scan inflates the data itself.
        Refused(HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Spaces(Bomb)), "/Filter 6 0 R", "\n", "[/FlateDecode]"), FileRefusedException.PdfLimits);
    }

    [Theory]
    [InlineData("/Filter /LZWDecode")]
    [InlineData("/Filter /L#5AWDecode")]
    [InlineData("/Filter /RunLengthDecode")]
    [InlineData("/Filter /R#4CDecode")]
    public void AC2_M1_lzw_and_run_length_streams_are_refused_however_their_name_is_written(string filter)
    {
        Refused(HostilePdf.WithStream("BT /F1 10 Tf 40 800 Td (x) Tj ET"u8.ToArray(), filter), FileRefusedException.Damaged);
    }

    [Fact]
    public void AC2_M1_the_scan_measures_nested_deflate_layers_without_a_dictionary()
    {
        // Twice compressed, declared once: PdfPig would not inflate the inner layer, but a mislabelled chain is measured.
        Refused(HostilePdf.WithStream(HostilePdf.Zlib(HostilePdf.Zlib(HostilePdf.Spaces(Bomb))), "/Filter [/F#6CateDecode /F#6CateDecode]"), FileRefusedException.PdfLimits);
    }

    [Fact]
    public void AC1_M1_an_ordinary_pdf_and_the_text_fixtures_are_still_read()
    {
        byte[] content = Encoding.ASCII.GetBytes("BT /F1 10 Tf 40 800 Td (" + string.Join(' ', Enumerable.Repeat("Synthetic evidence words", 4)) + ") Tj ET");

        Extract(HostilePdf.WithStream(HostilePdf.Zlib(content), "/Filter /FlateDecode")).Sections.Single().Text.ShouldContain("Synthetic evidence words");
        Extract(HostilePdf.WithStream(HostilePdf.Zlib(content), "/Filter /FlateDecode", "\r")).Sections.Single().Text.ShouldContain("Synthetic evidence words");
        Extract(SyntheticCvs.EnglishPdf()).TextState.ShouldBe(CvTextState.TextRead);
        Extract(SyntheticCvs.TurkishPdf()).TextState.ShouldBe(CvTextState.TextRead);
    }

    // ---- I-2: names and strings are tokens ----

    [Fact]
    public void AC2_I2_a_name_holding_the_word_stream_does_not_hide_deep_nesting()
    {
        Refused(HostilePdf.WithPageEntry("/Mainstream /Y " + new string('[', 101) + new string(']', 101)), FileRefusedException.Damaged);
    }

    // ---- I-4: linear ----

    [Fact]
    public async Task AC2_I4_a_pdf_of_many_stream_keywords_is_answered_quickly()
    {
        string junk = string.Concat(Enumerable.Repeat(">>stream\n", 500_000));
        byte[] pdf = HostilePdf.WithStream("BT /F1 10 Tf 40 800 Td (A synthetic page with words) Tj ET"u8.ToArray(), string.Empty, "\n", junk);

        Stopwatch watch = Stopwatch.StartNew();
        Task<FileRefusedException> scan = Task.Run(() => Should.Throw<FileRefusedException>(() => Extract(pdf)), TestContext.Current.CancellationToken);
        Task finished = await Task.WhenAny(scan, Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        watch.Stop();

        finished.ShouldBe(scan, "the scan finished");
        (await scan).Code.ShouldBe(FileRefusedException.PdfLimits);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    // ---- L-2: a scan failure is a refusal ----

    [Fact]
    public void AC2_L2_a_filter_name_the_scan_could_not_read_is_refused_as_damaged_not_an_error()
    {
        // Fix round 1 read the names after /Filter and took the first: an escaped name at the end of the dictionary left
        // none, and the index error escaped the reader as a 500.
        Refused(HostilePdf.WithStream(HostilePdf.Zlib("BT /F1 10 Tf 40 800 Td (x) Tj ET"u8.ToArray()), "<< /Length 41 /Filter /#46>>"), FileRefusedException.Damaged);
    }

    // ---- Revision 1: every encrypted PDF is refused ----

    [Fact]
    public void AC2_R1_an_encryption_entry_written_with_an_escape_is_still_seen()
    {
        byte[] restricted = SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], new PdfPasswords(User: string.Empty, Owner: "owner-only"));
        string text = Encoding.Latin1.GetString(restricted);
        byte[] escaped = Encoding.Latin1.GetBytes(text.Replace(" /Encrypt ", " /Encr#79pt ", StringComparison.Ordinal));
        escaped.Length.ShouldBe(restricted.Length + 2);

        Refused(escaped, FileRefusedException.Protected);
    }

    // ---- L-3: DOCX ----

    [Theory]
    [InlineData("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image")]
    [InlineData("http://schemas.openxmlformats.org/officeDocument/2006/relationships/package")]
    [InlineData("http://schemas.openxmlformats.org/officeDocument/2006/relationships/font")]
    public void AC2_L3_any_external_relationship_but_a_hyperlink_is_refused_as_macros(string type)
    {
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = [SyntheticCvs.DistinctivePhrase + " and more words here"], Relationships = [(type, "http://localhost:9/never-fetched.png", true)] }), FileRefusedException.Macros);
    }

    [Fact]
    public void AC2_L3_an_activex_part_outside_word_activex_is_refused_by_its_content_type()
    {
        Refused(SyntheticDocx.Build(new DocxContent
        {
            Paragraphs = ["Synthetic CV with enough words to be read as text."],
            Extra = [("word/embeddings/control1.xml", "<ax/>"u8.ToArray())],
            ContentTypeOverrides = [("/word/embeddings/control1.xml", "application/vnd.ms-office.activeX+xml")],
        }), FileRefusedException.Macros);
    }

    [Fact]
    public void AC2_L3_a_control_relationship_is_refused_as_macros()
    {
        Refused(SyntheticDocx.Build(new DocxContent
        {
            Paragraphs = ["Synthetic CV with enough words to be read as text."],
            Relationships = [("http://schemas.openxmlformats.org/officeDocument/2006/relationships/control", "embeddings/control1.xml", false)],
            Extra = [("word/embeddings/control1.xml", "<ax/>"u8.ToArray())],
        }), FileRefusedException.Macros);
    }

    [Fact]
    public void AC1_L3_an_external_hyperlink_and_internal_relationships_are_still_read()
    {
        byte[] linked = SyntheticDocx.Build(new DocxContent
        {
            Paragraphs = ["A synthetic CV with an ordinary hyperlink relationship and enough words."],
            Relationships =
            [
                ("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.test/", true),
                ("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "media/image1.png", false),
            ],
        });

        Extract(linked).TextState.ShouldBe(CvTextState.TextRead);
    }

    internal static string Ascii85(byte[] data)
    {
        var text = new StringBuilder(data.Length * 5 / 4 + 8);
        for (int i = 0; i < data.Length; i += 4)
        {
            int n = Math.Min(4, data.Length - i);
            uint value = 0;
            for (int j = 0; j < 4; j++)
            {
                value = (value << 8) | (j < n ? data[i + j] : 0u);
            }

            if (value == 0 && n == 4)
            {
                text.Append('z');
                continue;
            }

            char[] group = new char[5];
            for (int j = 4; j >= 0; j--)
            {
                group[j] = (char)('!' + (value % 85));
                value /= 85;
            }

            text.Append(group, 0, n + 1);
        }

        return text.ToString();
    }
}
