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
/// Spec 0015, AC-1, AC-2 and AC-3: PDF and DOCX are recognized by content and read without running anything; every
/// limit refuses with its own reason; below 50 letters or digits a file is kept as <i>No text found</i>.
/// </summary>
public sealed class CvTextExtractorTests
{
    private static CvExtraction Extract(byte[] file, CvLimits? limits = null, TimeProvider? clock = null) =>
        new CvTextExtractor(limits ?? CvLimits.Default, clock ?? new FakeTimeProvider()).Extract(file);

    private static void Refused(byte[] file, string code, CvLimits? limits = null, TimeProvider? clock = null) =>
        Should.Throw<FileRefusedException>(() => Extract(file, limits, clock)).Code.ShouldBe(code);

    private static string Words(int letters, int seed)
    {
        // Letters in short words separated by spaces: text that compresses like prose, never like a run of one letter.
        var random = new Random(seed);
        var text = new StringBuilder(letters + (letters / 5));
        int written = 0;
        while (written < letters)
        {
            int word = Math.Min(random.Next(2, 9), letters - written);
            for (int i = 0; i < word; i++)
            {
                text.Append((char)('a' + random.Next(26)));
            }

            written += word;
            if (written < letters)
            {
                text.Append(' ');
            }
        }

        return text.ToString();
    }

    // ---- AC-1: read ----

    [Fact]
    public void AC1_a_turkish_pdf_is_read_page_by_page_with_its_letters()
    {
        CvExtraction read = Extract(SyntheticCvs.TurkishPdf());

        (read.Format, read.PageCount, read.TextState).ShouldBe((CvFormat.Pdf, 2, CvTextState.TextRead));
        read.Sections.Select(s => s.Number).ShouldBe([1, 2]);
        read.Sections[0].Text.Split('\n').ShouldBe(SyntheticCvs.TurkishPage1);
        read.Sections[1].Text.Split('\n').ShouldBe(SyntheticCvs.TurkishPage2);
    }

    [Fact]
    public void AC1_an_english_pdf_is_read()
    {
        CvExtraction read = Extract(SyntheticCvs.EnglishPdf());

        (read.Format, read.PageCount, read.TextState).ShouldBe((CvFormat.Pdf, 1, CvTextState.TextRead));
        read.Sections.Single().Text.Split('\n').ShouldBe(SyntheticCvs.EnglishPage);
    }

    [Fact]
    public void AC1_AC4_a_turkish_docx_is_read_in_paragraph_order_with_its_table_and_text_box_and_without_header_or_footer()
    {
        CvExtraction read = Extract(SyntheticCvs.TurkishDocx());

        (read.Format, read.PageCount, read.TextState).ShouldBe((CvFormat.Docx, (int?)null, CvTextState.TextRead));
        read.Sections.Single().Number.ShouldBe(1);
        read.Sections.Single().Text.Split('\n').ShouldBe(
        [
            .. SyntheticCvs.TurkishDocxParagraphs,
            "Diller	İngilizce (C1), Almanca (B1)", // fix round 1 (review H-1): a table row is one line, cells joined by a tab
            "Sertifika: Azure Developer Associate (2022)",
        ]);
        read.Sections.Single().Text.ShouldNotContain("Sayfa 1");
        read.Sections.Single().Text.ShouldNotContain("CV –");
    }

    [Fact]
    public void AC1_tabs_and_line_breaks_inside_a_paragraph_are_kept()
    {
        Extract(SyntheticDocx.Paragraphs("Skills:\tC#, SQL\nTools:\tGit", "Second paragraph with plenty of words in it"))
            .Sections.Single().Text.ShouldBe("Skills:\tC#, SQL\nTools:\tGit\nSecond paragraph with plenty of words in it");
    }

    [Fact]
    public void AC1_a_5_MB_pdf_and_a_20_page_pdf_are_accepted()
    {
        byte[] large = SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], padToBytes: CandidateCv.MaxSizeBytes);
        large.Length.ShouldBe(5 * 1024 * 1024);

        Extract(large).TextState.ShouldBe(CvTextState.TextRead);
        Extract(SyntheticPdf.Pages(20)).PageCount.ShouldBe(20);
    }

    [Fact]
    public void AC2_R1_a_pdf_with_only_usage_restrictions_is_refused_as_protected()
    {
        // Spec Revision 1 (fix round 2, review M-1): the streams of an encrypted PDF cannot be measured before decryption,
        // so a PDF that opens without a password but is encrypted is refused too; HR asks for an unprotected copy.
        byte[] restricted = SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], new PdfPasswords(User: string.Empty, Owner: "owner-only"));

        Refused(restricted, FileRefusedException.Protected);
    }

    [Fact]
    public void AC1_the_header_may_follow_a_little_preamble_as_readers_allow()
    {
        byte[] pdf = SyntheticCvs.EnglishPdf();

        Extract([.. "\n\n"u8.ToArray(), .. pdf]).Format.ShouldBe(CvFormat.Pdf);
    }

    // ---- AC-2: refused ----

    [Fact]
    public void AC2_an_empty_file_is_refused() => Refused([], FileRefusedException.Empty);

    [Fact]
    public void AC2_a_file_of_5_MB_and_one_byte_is_refused()
    {
        Refused(SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], padToBytes: CandidateCv.MaxSizeBytes + 1), FileRefusedException.TooLarge);
    }

    public static TheoryData<string, byte[]> NotPdfOrDocx => new()
    {
        { "executable", [(byte)'M', (byte)'Z', 0x90, 0x00, .. new byte[200]] },
        { "png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[200]] },
        { "txt", Encoding.UTF8.GetBytes("Ayşe Nur Yılmaz\nKıdemli Muhasebe Uzmanı\n" + new string('x', 300)) },
        { "doc", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[400]] },
        { "rtf", Encoding.ASCII.GetBytes(@"{\rtf1\ansi Synthetic CV text with words}") },
        { "pdf in name only", Encoding.ASCII.GetBytes("This file is called cv.pdf but it is plain text, not a PDF at all.") },
    };

    [Theory]
    [MemberData(nameof(NotPdfOrDocx))]
    public void AC2_anything_but_a_pdf_or_docx_by_content_is_refused(string kind, byte[] file)
    {
        _ = kind;
        Refused(file, FileRefusedException.UnsupportedFormat);
    }

    [Fact]
    public void AC2_a_zip_that_is_not_a_word_document_is_refused()
    {
        byte[] odt = SyntheticDocx.Build(new DocxContent { Paragraphs = ["text"], MainContentType = "application/vnd.oasis.opendocument.text" });

        Refused(odt, FileRefusedException.UnsupportedFormat);
    }

    [Fact]
    public void AC2_a_macro_carrying_docx_is_refused()
    {
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = ["Synthetic CV"], MainContentType = SyntheticDocx.MacroContentType, VbaProject = true }), FileRefusedException.Macros);
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = ["Synthetic CV"], VbaProject = true }), FileRefusedException.Macros);
    }

    [Fact]
    public void AC2_a_pdf_of_21_pages_is_refused() => Refused(SyntheticPdf.Pages(21), FileRefusedException.TooManyPages);

    [Fact]
    public void AC2_a_pdf_that_needs_a_password_is_refused_as_protected()
    {
        Refused(SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], new PdfPasswords(User: "user-secret", Owner: "owner-secret")), FileRefusedException.Protected);
    }

    [Fact]
    public void AC2_a_truncated_pdf_and_a_truncated_docx_are_refused_as_damaged()
    {
        byte[] pdf = SyntheticCvs.TurkishPdf();
        byte[] docx = SyntheticCvs.TurkishDocx();

        Refused(pdf[..(pdf.Length * 2 / 3)], FileRefusedException.Damaged);
        Refused(docx[..(docx.Length / 2)], FileRefusedException.Damaged);
    }

    [Fact]
    public void AC2_a_pdf_whose_body_is_garbage_is_refused_as_damaged()
    {
        Refused(Encoding.ASCII.GetBytes("%PDF-1.4\n" + new string('#', 500) + "\n%%EOF\n"), FileRefusedException.Damaged);
    }

    [Fact]
    public void AC2_a_docx_expanding_past_25_MB_is_refused()
    {
        byte[] bomb = SyntheticDocx.Build(new DocxContent
        {
            Paragraphs = ["Synthetic CV"],
            Extra = [.. Enumerable.Range(0, 27).Select(i => ($"word/media/part{i}.bin", SyntheticDocx.Compressible(1024 * 1024, i)))],
        });
        bomb.Length.ShouldBeLessThan(CandidateCv.MaxSizeBytes, "the archive itself is small: only its unpacked size is over");

        Refused(bomb, FileRefusedException.ArchiveLimits);
    }

    [Fact]
    public void AC2_a_docx_whose_headers_lie_about_its_size_is_refused_by_counting_the_real_bytes()
    {
        // Every declared size says 100 bytes; the document part itself really unpacks to 26 MB, within the ratio of 100.
        var random = new Random(7);
        string sparse = string.Create(26 * 1024 * 1024, random, (chars, r) =>
        {
            chars.Fill(' ');
            for (int i = 0; i < chars.Length; i += 64)
            {
                chars[i] = (char)('a' + r.Next(26));
            }
        });
        byte[] honest = SyntheticDocx.Paragraphs(sparse);
        honest.Length.ShouldBeLessThan(CandidateCv.MaxSizeBytes);
        byte[] lying = SyntheticDocx.WithDeclaredSizes(honest, declared: 100);

        Exception refused = Should.Throw<FileRefusedException>(() => Extract(lying));
        ((FileRefusedException)refused).Code.ShouldBeOneOf(FileRefusedException.ArchiveLimits, FileRefusedException.Damaged);
    }

    [Fact]
    public void AC2_a_docx_with_1001_entries_is_refused_and_1000_are_accepted()
    {
        // The document has 4 entries of its own ([Content_Types].xml, two relationship parts, the document).
        DocxContent With(int extra) => new() { Paragraphs = [Words(80, 1)], Extra = [.. Enumerable.Range(0, extra).Select(i => ($"customXml/item{i}.xml", "<a/>"u8.ToArray()))] };

        Extract(SyntheticDocx.Build(With(996))).TextState.ShouldBe(CvTextState.TextRead);
        Refused(SyntheticDocx.Build(With(997)), FileRefusedException.ArchiveLimits);
    }

    [Fact]
    public void AC2_a_docx_with_an_entry_expanding_more_than_100_times_is_refused()
    {
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = ["Synthetic CV"], Extra = [("word/media/zeros.bin", new byte[2 * 1024 * 1024])] }), FileRefusedException.ArchiveLimits);
    }

    [Fact]
    public void AC2_a_docx_whose_xml_declares_a_document_type_is_refused_and_no_entity_is_fetched()
    {
        // The entity points at a closed local port: a fetch would fail differently or hang; the refusal comes first.
        Refused(SyntheticDocx.Build(new DocxContent { Paragraphs = ["&ext;"], DocumentType = true }), FileRefusedException.DocumentType);
    }

    [Fact]
    public void AC2_a_file_yielding_100001_characters_is_refused_and_100000_are_accepted()
    {
        Extract(SyntheticDocx.Paragraphs(Words(100_000 - 20_000, 11).PadRight(100_000, 'z')[..100_000])).TextState.ShouldBe(CvTextState.TextRead);
        Refused(SyntheticDocx.Paragraphs(Words(100_001 - 20_000, 11).PadRight(100_001, 'z')[..100_001]), FileRefusedException.TextTooLong);
    }

    [Fact]
    public void AC2_characters_are_counted_as_code_points_not_utf16_units()
    {
        string emoji = string.Concat(Enumerable.Repeat("👍", 50_000)); // 100,000 UTF-16 units, 50,000 code points
        string text = Words(50_000, 5)[..49_999] + " " + emoji;      // 100,000 code points

        Extract(SyntheticDocx.Paragraphs(text)).TextState.ShouldBe(CvTextState.TextRead);
    }

    [Fact]
    public void AC2_reading_past_the_time_limit_is_refused()
    {
        var clock = new FakeTimeProvider { AutoAdvanceAmount = TimeSpan.FromMilliseconds(600) };
        CvLimits lowered = CvLimits.Default with { ReadTimeLimit = TimeSpan.FromSeconds(1) };

        Refused(SyntheticPdf.Pages(5), FileRefusedException.TooSlow, lowered, clock);
        Refused(SyntheticCvs.TurkishDocx(), FileRefusedException.TooSlow, lowered, clock);
    }

    [Fact]
    public void AC2_within_the_time_limit_the_same_files_are_read()
    {
        var clock = new FakeTimeProvider { AutoAdvanceAmount = TimeSpan.FromMilliseconds(1) };

        Extract(SyntheticPdf.Pages(5), clock: clock).PageCount.ShouldBe(5);
    }

    // ---- AC-3: no text found ----

    [Fact]
    public void AC3_an_image_only_pdf_and_an_image_only_docx_are_kept_with_no_text_found()
    {
        CvExtraction scan = Extract(SyntheticPdf.Build([PdfPage.Scan(), PdfPage.Scan()]));
        CvExtraction picture = Extract(SyntheticDocx.Build(new DocxContent { ImageOnly = true }));

        (scan.Format, scan.PageCount, scan.TextState).ShouldBe((CvFormat.Pdf, 2, CvTextState.NoTextFound));
        (picture.Format, picture.TextState).ShouldBe((CvFormat.Docx, CvTextState.NoTextFound));
    }

    [Fact]
    public void AC3_fifty_letters_or_digits_are_text_read_and_49_are_no_text_found()
    {
        // Spaces and punctuation do not count; letters of any script and digits do.
        string fifty = "Çağrı 2019 – " + new string('ş', 40) + " !!";     // 5 + 4 + 40 = 49 … plus one below
        Extract(SyntheticDocx.Paragraphs(fifty + "x")).TextState.ShouldBe(CvTextState.TextRead);
        Extract(SyntheticDocx.Paragraphs(fifty)).TextState.ShouldBe(CvTextState.NoTextFound);
        Extract(SyntheticPdf.Text(["A1 " + new string('b', 48)])).TextState.ShouldBe(CvTextState.TextRead);
        Extract(SyntheticPdf.Text(["A1 " + new string('b', 47)])).TextState.ShouldBe(CvTextState.NoTextFound);
    }

    [Fact]
    public void AC9_an_extraction_never_prints_its_text()
    {
        CvExtraction read = Extract(SyntheticCvs.TurkishPdf());

        read.ToString().ShouldNotContain("Yılmaz");
        read.Sections[0].ToString().ShouldNotContain("Yılmaz");
    }
}
