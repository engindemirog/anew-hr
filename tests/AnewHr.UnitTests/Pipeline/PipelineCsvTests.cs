using System.Text;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Recruiting;
using Microsoft.VisualBasic.FileIO;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>
/// Spec 0021, AC-1 and AC-3: the file is the boundary. Byte-order mark, the nine columns in their order, CRLF row ends,
/// both separators, RFC 4180 quoting, the formula guard on every cell, UTC dates, and a read-back through a standard
/// CSV reader (<see cref="TextFieldParser"/>, part of the .NET runtime).
/// </summary>
public sealed class PipelineCsvTests
{
    private const string Position = "POZ-2026-001";

    private static readonly DateTimeOffset Applied = new(2026, 12, 1, 23, 30, 0, TimeSpan.Zero);

    /// <summary>The texts as the server's English file names them; a key not listed comes back as <c>?key</c> so a test sees it.</summary>
    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        ["export.file.position"] = "Position",
        ["export.file.positionTitle"] = "Position title",
        ["export.file.application"] = "Application",
        ["export.file.stage"] = "Stage",
        ["export.file.status"] = "Status",
        ["export.file.archiveReason"] = "Archive reason",
        ["export.file.appliedOn"] = "Applied on (UTC)",
        ["export.file.inStageSince"] = "In stage since (UTC)",
        ["export.file.archivedOn"] = "Archived on (UTC)",
        ["export.file.active"] = "Active",
        ["export.file.archived"] = "Archived",
        ["applicationStage.Screening"] = "Screening",
        ["applicationStage.Interview"] = "Interview",
        ["applicationStage.Offer"] = "Offer",
        ["applicationStage.Outcome"] = "Outcome",
        ["archiveReason.OfferDeclined"] = "Offer declined",
        ["archiveReason.CandidateWithdrew"] = "Candidate withdrew",
    };

    private static readonly Dictionary<string, string> Turkish = new(StringComparer.Ordinal)
    {
        ["export.file.position"] = "Pozisyon",
        ["export.file.positionTitle"] = "Pozisyon başlığı",
        ["export.file.application"] = "Başvuru",
        ["export.file.stage"] = "Aşama",
        ["export.file.status"] = "Durum",
        ["export.file.archiveReason"] = "Arşivleme nedeni",
        ["export.file.appliedOn"] = "Başvuru tarihi (UTC)",
        ["export.file.inStageSince"] = "Aşamada olduğu tarih (UTC)",
        ["export.file.archivedOn"] = "Arşivlenme tarihi (UTC)",
        ["export.file.active"] = "Etkin",
        ["export.file.archived"] = "Arşivlendi",
        ["applicationStage.Screening"] = "Ön değerlendirme",
        ["applicationStage.Interview"] = "Mülakat",
        ["applicationStage.Offer"] = "Teklif",
        ["applicationStage.Outcome"] = "Sonuç",
        ["archiveReason.OfferDeclined"] = "Teklif reddedildi",
        ["archiveReason.CandidateWithdrew"] = "Aday çekildi",
    };

    private static Func<string, string> Texts(Dictionary<string, string> texts) => key => texts.TryGetValue(key, out string? text) ? text : $"?{key}";

    private static PipelineCardView Card(string businessId, ApplicationStage stage, DateTimeOffset applied, DateTimeOffset? inStage = null, DateTimeOffset? archivedAt = null, ArchiveReason? reason = null) =>
        new(Guid.NewGuid(), businessId, stage, true, applied, inStage ?? applied, archivedAt is not null, archivedAt, reason, 7, false);

    private static readonly PipelineCardView[] Board =
    [
        Card("A-0001", ApplicationStage.Screening, Applied),
        Card("A-0002", ApplicationStage.Interview, Applied.AddDays(1), inStage: Applied.AddDays(3)),
        Card("A-0003", ApplicationStage.Offer, Applied.AddDays(2), inStage: Applied.AddDays(4), archivedAt: Applied.AddDays(5), reason: ArchiveReason.OfferDeclined),
    ];

    private static byte[] Write(IEnumerable<PipelineCardView> cards, CsvSeparator separator = CsvSeparator.Comma, string title = "Backend Developer", Dictionary<string, string>? texts = null) =>
        PipelineCsv.Write(separator, Texts(texts ?? English), Position, title, cards);

    /// <summary>The file without its byte-order mark, as text.</summary>
    private static string TextOf(byte[] file) => new UTF8Encoding(false).GetString(file, 3, file.Length - 3);

    /// <summary>Reads the file back as a standard CSV reader would, given the separator.</summary>
    private static List<string[]> ReadBack(byte[] file, CsvSeparator separator)
    {
        using var parser = new TextFieldParser(new MemoryStream(file), Encoding.UTF8, detectEncoding: true)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false,
        };
        parser.SetDelimiters(separator == CsvSeparator.Comma ? "," : ";");
        List<string[]> rows = [];
        while (!parser.EndOfData)
        {
            rows.Add(parser.ReadFields()!);
        }

        return rows;
    }

    [Fact]
    public void AC1_the_file_starts_with_the_byte_order_mark_and_every_row_ends_with_CRLF()
    {
        byte[] file = Write(Board);

        file[..3].ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
        string text = TextOf(file);
        text.ShouldEndWith("\r\n");
        text.Split("\r\n").Length.ShouldBe(1 + Board.Length + 1, "a heading row, one row per application, nothing after the last CRLF");
        text.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain('\n');
        text.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain('\r');
    }

    [Fact]
    public void AC1_the_heading_row_holds_the_nine_columns_in_their_order()
    {
        TextOf(Write([])).ShouldBe("Position,Position title,Application,Stage,Status,Archive reason,Applied on (UTC),In stage since (UTC),Archived on (UTC)\r\n");
    }

    [Fact]
    public void AC1_rows_follow_the_given_order_with_ids_as_stored_stage_status_reason_and_UTC_dates()
    {
        TextOf(Write(Board)).Split("\r\n")[1..^1].ShouldBe(
        [
            "POZ-2026-001,Backend Developer,A-0001,Screening,Active,,2026-12-01,2026-12-01,",
            "POZ-2026-001,Backend Developer,A-0002,Interview,Active,,2026-12-02,2026-12-04,",
            "POZ-2026-001,Backend Developer,A-0003,Offer,Archived,Offer declined,2026-12-03,2026-12-05,2026-12-06",
        ]);
    }

    [Fact]
    public void AC1_a_time_with_another_offset_is_written_as_its_UTC_date()
    {
        // 01:30 in Istanbul (UTC+3) is 22:30 UTC the day before: the file carries the UTC date.
        var istanbul = new DateTimeOffset(2026, 12, 2, 1, 30, 0, TimeSpan.FromHours(3));

        TextOf(Write([Card("A-0001", ApplicationStage.Screening, istanbul)])).Split("\r\n")[1].ShouldContain(",2026-12-01,2026-12-01,");
    }

    [Fact]
    public void AC1_the_texts_are_the_given_language_and_Turkish_letters_survive_the_semicolon_file()
    {
        byte[] file = Write(Board, CsvSeparator.Semicolon, "Kıdemli Yazılım Geliştirici — İstanbul, Şişli", Turkish);

        List<string[]> rows = ReadBack(file, CsvSeparator.Semicolon);
        rows[0].ShouldBe(["Pozisyon", "Pozisyon başlığı", "Başvuru", "Aşama", "Durum", "Arşivleme nedeni", "Başvuru tarihi (UTC)", "Aşamada olduğu tarih (UTC)", "Arşivlenme tarihi (UTC)"]);
        rows[3].ShouldBe(["POZ-2026-001", "Kıdemli Yazılım Geliştirici — İstanbul, Şişli", "A-0003", "Teklif", "Arşivlendi", "Teklif reddedildi", "2026-12-03", "2026-12-05", "2026-12-06"]);
        rows[1][3..5].ShouldBe(["Ön değerlendirme", "Etkin"]);
        TextOf(file).ShouldContain("Kıdemli Yazılım Geliştirici — İstanbul, Şişli;", Case.Sensitive, "a comma inside a semicolon file needs no quotes");
    }

    [Theory]
    [InlineData(CsvSeparator.Comma, ',')]
    [InlineData(CsvSeparator.Semicolon, ';')]
    public void AC1_the_chosen_separator_separates_and_a_standard_reader_reads_back_exactly_the_values_written(CsvSeparator separator, char expected)
    {
        byte[] file = Write(Board, separator);

        TextOf(file).Split("\r\n")[0].Count(c => c == expected).ShouldBe(8);
        List<string[]> rows = ReadBack(file, separator);
        rows.Count.ShouldBe(4);
        rows.ShouldAllBe(r => r.Length == 9);
        rows[2].ShouldBe(["POZ-2026-001", "Backend Developer", "A-0002", "Interview", "Active", "", "2026-12-02", "2026-12-04", ""]);
    }

    public static TheoryData<string> FormulaStarts => ["=", "+", "-", "@", "\t", "\r", "＝", "＋", "－", "＠"];

    [Theory]
    [MemberData(nameof(FormulaStarts))]
    public void AC3_a_cell_starting_with_a_formula_character_is_written_with_a_leading_apostrophe(string start)
    {
        string title = start + "SUM(A1:A9)";

        foreach (CsvSeparator separator in Enum.GetValues<CsvSeparator>())
        {
            byte[] file = Write([Card("A-0001", ApplicationStage.Screening, Applied)], separator, title);

            ReadBack(file, separator)[1][1].ShouldBe("'" + title, $"{separator}, U+{(int)start[0]:X4}");
        }
    }

    [Theory]
    [MemberData(nameof(FormulaStarts))]
    public void AC3_the_guard_applies_to_every_cell_not_only_the_title(string start)
    {
        PipelineCsv.Cell(start + "1", ',').ShouldStartWith(start == "\r" ? "\"'" : "'");
        PipelineCsv.Cell(start + "1", ';').ShouldStartWith(start == "\r" ? "\"'" : "'");
    }

    [Theory]
    [InlineData(CsvSeparator.Comma)]
    [InlineData(CsvSeparator.Semicolon)]
    public void AC3_a_title_with_a_comma_a_semicolon_a_quote_and_a_line_break_is_quoted_with_the_quote_doubled_and_reads_back_unchanged(CsvSeparator separator)
    {
        const string title = "Developer, \"Senior\"; Team A\r\nand B\nnext";

        byte[] file = Write([Card("A-0001", ApplicationStage.Screening, Applied)], separator, title);

        TextOf(file).ShouldContain("\"Developer, \"\"Senior\"\"; Team A\r\nand B\nnext\"");
        List<string[]> rows = ReadBack(file, separator);
        rows.Count.ShouldBe(2);
        rows[1][1].ShouldBe(title);
        rows[1][2].ShouldBe("A-0001");
    }

    [Fact]
    public void AC3_an_ordinary_title_is_written_unquoted_and_unprefixed()
    {
        TextOf(Write([Card("A-0001", ApplicationStage.Screening, Applied)], title: "Backend Developer 2026")).Split("\r\n")[1]
            .ShouldStartWith("POZ-2026-001,Backend Developer 2026,A-0001,");
    }

    [Theory]
    [InlineData("a=b", "a=b")]
    [InlineData(" =1", " =1")]
    [InlineData("'=1", "'=1")]
    [InlineData("", "")]
    public void AC3_only_the_first_character_decides(string value, string written)
    {
        PipelineCsv.Cell(value, ',').ShouldBe(written);
    }

    [Theory]
    [InlineData("a,b", ',', "\"a,b\"")]
    [InlineData("a,b", ';', "a,b")]
    [InlineData("a;b", ';', "\"a;b\"")]
    [InlineData("a;b", ',', "a;b")]
    [InlineData("say \"hi\"", ',', "\"say \"\"hi\"\"\"")]
    [InlineData("a\nb", ';', "\"a\nb\"")]
    [InlineData("a\rb", ',', "\"a\rb\"")]
    public void AC3_quoting_follows_RFC_4180_for_the_chosen_separator(string value, char separator, string written)
    {
        PipelineCsv.Cell(value, separator).ShouldBe(written);
    }

    [Fact]
    public void AC4_no_application_gives_the_heading_row_only()
    {
        byte[] file = Write([]);

        ReadBack(file, CsvSeparator.Comma).Count.ShouldBe(1);
        TextOf(file).Split("\r\n").Length.ShouldBe(2);
    }

    [Fact]
    public void AC7_no_raw_key_is_written_when_every_text_is_given()
    {
        TextOf(Write(Board, texts: Turkish)).ShouldNotContain("?");
    }
}
