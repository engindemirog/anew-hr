using System.Text;
using AnewHr.Application.Features.Candidates.Import;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>
/// Spec 0022, AC-1, AC-2 (field count) and AC-4: the file is the boundary. Encodings, the byte-order mark, separators,
/// RFC 4180 quoting, row ends, the heading rules, empty rows and their numbers, and the limits — each refusal with its
/// code and, where the rule names one, its row; never a value.
/// </summary>
public sealed class CandidateCsvReaderTests
{
    public const string Heading = "full_name,email,phone,source,consent_status,consent_date,retention_end";

    public const string Row = "Ayşe Yılmaz,ayse@example.test,,Email,Given,2026-12-01,2027-12-01";

    private static readonly UTF8Encoding Utf8 = new(false);

    public static byte[] Bytes(string text, bool bom = false) => [.. bom ? new byte[] { 0xEF, 0xBB, 0xBF } : [], .. Utf8.GetBytes(text)];

    private static CsvReadResult Read(string text, bool bom = false) => CandidateCsvReader.Read(Bytes(text, bom));

    private static IReadOnlyList<CsvRow> Rows(string text, bool bom = false)
    {
        CsvReadResult result = Read(text, bom);
        result.Refusal.ShouldBeNull();
        return result.Rows;
    }

    private static void Refused(CsvReadResult result, string code, int? row = null)
    {
        result.Refusal.ShouldBe(code);
        result.RefusalRow.ShouldBe(row);
        result.Rows.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\r\n", false)]
    [InlineData("\n", false)]
    [InlineData("\r\n", true)]
    [InlineData("\n", true)]
    public void AC1_reads_a_file_with_either_row_end_with_or_without_a_byte_order_mark(string end, bool bom)
    {
        IReadOnlyList<CsvRow> rows = Rows(Heading + end + Row + end + Row.Replace("Ayşe", "Can", StringComparison.Ordinal), bom);

        rows.Count.ShouldBe(2);
        rows[0].Number.ShouldBe(2);
        rows[0][ImportColumn.FullName].ShouldBe("Ayşe Yılmaz");
        rows[0][ImportColumn.Email].ShouldBe("ayse@example.test");
        rows[0][ImportColumn.Phone].ShouldBe(string.Empty);
        rows[0][ImportColumn.RetentionEnd].ShouldBe("2027-12-01");
        rows[1].Number.ShouldBe(3);
        rows[1][ImportColumn.FullName].ShouldBe("Can Yılmaz");
    }

    [Fact]
    public void AC1_reads_semicolons_and_keeps_commas_as_text()
    {
        IReadOnlyList<CsvRow> rows = Rows(Heading.Replace(',', ';') + "\r\n" + "Yılmaz, Ayşe;ayse@example.test;;Email;Given;01.12.2026;01.12.2027\r\n");

        rows.Single()[ImportColumn.FullName].ShouldBe("Yılmaz, Ayşe");
        rows.Single()[ImportColumn.ConsentDate].ShouldBe("01.12.2026");
    }

    [Fact]
    public void AC1_matches_headings_in_any_order_and_letter_case_with_surrounding_spaces()
    {
        IReadOnlyList<CsvRow> rows = Rows(" Retention_End ,EMAIL,phone,  Full_Name,source,Consent_Status,consent_date\n2027-12-01,a@example.test,,Ayşe,Email,NotGiven,\n");

        CsvRow row = rows.Single();
        row[ImportColumn.FullName].ShouldBe("Ayşe");
        row[ImportColumn.Email].ShouldBe("a@example.test");
        row[ImportColumn.ConsentStatus].ShouldBe("NotGiven");
        row[ImportColumn.ConsentDate].ShouldBe(string.Empty);
        row[ImportColumn.RetentionEnd].ShouldBe("2027-12-01");
    }

    [Fact]
    public void AC1_quoted_fields_hold_the_separator_a_doubled_quote_line_breaks_and_surrounding_spaces()
    {
        IReadOnlyList<CsvRow> rows = Rows(Heading + "\r\n\"  Yılmaz, \"\"Ayşe\"\"  \",\"a@example.test\",\"\",Email,Given,2026-12-01,2027-12-01\r\n\"Line\r\nbreak\",b@example.test,,Email,Given,2026-12-01,2027-12-01");

        rows[0][ImportColumn.FullName].ShouldBe("  Yılmaz, \"Ayşe\"  ");
        rows[0][ImportColumn.Email].ShouldBe("a@example.test");
        rows[0][ImportColumn.Phone].ShouldBe(string.Empty);
        rows[1][ImportColumn.FullName].ShouldBe("Line\r\nbreak", "a line break inside quotes belongs to the field (the row rules refuse it)");
        rows[1].Number.ShouldBe(3, "a spreadsheet numbers records, not lines");
    }

    [Fact]
    public void AC1_a_quote_inside_an_unquoted_field_is_text()
    {
        Rows(Heading + "\nAli \"Ace\" Veli,a@example.test,,Email,Given,2026-12-01,2027-12-01")
            .Single()[ImportColumn.FullName].ShouldBe("Ali \"Ace\" Veli");
    }

    [Fact]
    public void AC1_empty_rows_are_skipped_wherever_they_are_and_keep_their_number()
    {
        IReadOnlyList<CsvRow> rows = Rows(Heading + "\r\n\r\n" + Row + "\r\n,,,,,,\r\n     \r\n" + Row + "\r\n , , , ,\t, , \r\n\r\n");

        rows.Select(r => r.Number).ShouldBe([3, 6]);
    }

    [Fact]
    public void AC2_a_row_with_a_field_more_or_less_is_kept_with_its_count_for_the_row_rules()
    {
        IReadOnlyList<CsvRow> rows = Rows(Heading + "\n" + Row + ",extra\n" + "Ayşe,a@example.test,,Email,Given,2026-12-01\n" + Row + ",,,,,,,,,,,,,");

        rows.Select(r => r.FieldCount).ShouldBe([8, 6, 20]);
        rows[1][ImportColumn.RetentionEnd].ShouldBeNull();
    }

    [Theory]
    [InlineData(",,,,,,,,x")]
    [InlineData(",,,,,,,,,,,,,,,,,,,, x ,")]
    [InlineData(",,,,,,,,\"x\"")]
    public void AC2_a_row_whose_only_content_is_past_the_eighth_field_is_kept_and_refused_for_its_field_count(string row)
    {
        IReadOnlyList<CsvRow> rows = Rows(Heading + "\n" + Row + "\n" + row + "\n,,,,,,,, ,\t,\n");

        rows.Select(r => r.Number).ShouldBe([2, 3], "the row past the eighth field holds content; the blank row 4 is skipped");
        CandidateImportRows.Check(rows, new DateOnly(2026, 12, 5)).Refusals.Select(r => (r.Row, r.Column, r.Reason))
            .ShouldBe([(3, (ImportColumn?)null, ImportReason.FieldCount)]);
    }

    [Fact]
    public void AC2_a_nul_character_inside_a_field_of_a_utf8_file_is_refused_at_its_row_and_column()
    {
        IReadOnlyList<CsvRow> rows = Rows(Heading + "\n" + Row + "\nAy\u0000se,b@example.test,,Email,Given,2026-12-01,2027-12-01\n");

        rows.Select(r => r.Number).ShouldBe([2, 3]);
        CandidateImportRows.Check(rows, new DateOnly(2026, 12, 5)).Refusals.Select(r => (r.Row, r.Column, r.Reason))
            .ShouldBe([(3, (ImportColumn?)ImportColumn.FullName, ImportReason.Character)]);
    }

    [Fact]
    public void AC4_a_utf16_file_without_a_byte_order_mark_is_still_not_utf8_whatever_its_rows_hold()
    {
        string text = Heading + "\r\n" + Row + "\r\n";

        Refused(CandidateCsvReader.Read(Encoding.BigEndianUnicode.GetBytes(text)), CsvFileRefusal.NotUtf8);
        Refused(CandidateCsvReader.Read(Encoding.Unicode.GetBytes("\r\n" + text)), CsvFileRefusal.NotUtf8);
        Refused(CandidateCsvReader.Read(Encoding.BigEndianUnicode.GetBytes("\n\n" + text)), CsvFileRefusal.NotUtf8);
        Refused(CandidateCsvReader.Read(Encoding.Unicode.GetBytes(Heading)), CsvFileRefusal.NotUtf8);
        Refused(CandidateCsvReader.Read(new UTF32Encoding(false, false).GetBytes(text)), CsvFileRefusal.NotUtf8);
        Refused(Read("full_name,email,phone,source,consent_\u0000status,consent_date,retention_end\n" + Row), CsvFileRefusal.NotUtf8);
    }

    [Fact]
    public void AC4_the_file_s_name_and_type_are_not_inputs_content_decides()
    {
        // The reader takes bytes only: there is nothing else to pass.
        typeof(CandidateCsvReader).GetMethods().Where(m => m.Name == nameof(CandidateCsvReader.Read))
            .ShouldAllBe(m => m.GetParameters().Length == 1);
    }

    [Fact]
    public void AC4_an_empty_file_or_a_byte_order_mark_alone_is_refused()
    {
        Refused(CandidateCsvReader.Read([]), CsvFileRefusal.Empty);
        Refused(CandidateCsvReader.Read([0xEF, 0xBB, 0xBF]), CsvFileRefusal.Empty);
    }

    [Fact]
    public void AC4_a_heading_only_is_refused_as_no_rows()
    {
        Refused(Read(Heading), CsvFileRefusal.NoRows);
        Refused(Read(Heading + "\r\n\r\n,,,,,,\r\n"), CsvFileRefusal.NoRows);
    }

    [Fact]
    public void AC4_a_file_without_a_heading_row_is_refused()
    {
        Refused(Read(Row + "\n" + Row), CsvFileRefusal.Headings);
        Refused(Read("\n" + Heading + "\n" + Row), CsvFileRefusal.Separator);
    }

    [Theory]
    [InlineData("full_name,email,phone,source,consent_status,consent_date")]
    [InlineData("full_name,email,phone,source,consent_status,consent_date,retention_end,stage")]
    [InlineData("full_name,email,phone,source,consent_status,consent_date,retention_ends")]
    [InlineData("full_name,email,email,source,consent_status,consent_date,retention_end")]
    [InlineData("full_name,EMAIL,Email,source,consent_status,consent_date,retention_end")]
    [InlineData("full name,email,phone,source,consent_status,consent_date,retention_end")]
    [InlineData("ad_soyad,email,phone,source,consent_status,consent_date,retention_end")]
    public void AC4_a_missing_unknown_or_repeated_heading_is_refused(string heading) =>
        Refused(Read(heading + "\n" + Row), CsvFileRefusal.Headings);

    [Theory]
    [InlineData("full_name,email,phone;source,consent_status,consent_date,retention_end")]
    [InlineData("full_name email phone source consent_status consent_date retention_end")]
    [InlineData("full_name\temail\tphone\tsource\tconsent_status\tconsent_date\tretention_end")]
    public void AC4_both_or_neither_separator_in_the_heading_row_is_refused(string heading) =>
        Refused(Read(heading + "\n" + Row), CsvFileRefusal.Separator);

    [Fact]
    public void AC4_a_windows_1254_file_with_turkish_letters_is_not_utf8()
    {
        // "Ayşe Yılmaz" as Windows-1254 writes it: ş = 0xFE, ı = 0xFD — never valid UTF-8.
        byte[] heading = Encoding.ASCII.GetBytes(Heading + "\r\n");
        byte[] row = [.. "Ay"u8, 0xFE, .. "e Y"u8, 0xFD, .. "lmaz,a@example.test,,Email,Given,2026-12-01,2027-12-01\r\n"u8];

        Refused(CandidateCsvReader.Read([.. heading, .. row]), CsvFileRefusal.NotUtf8);
    }

    [Fact]
    public void AC4_a_utf16_file_with_or_without_its_byte_order_mark_is_not_utf8()
    {
        string text = Heading + "\r\n" + Row + "\r\n";

        Refused(CandidateCsvReader.Read([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)]), CsvFileRefusal.NotUtf8);
        Refused(CandidateCsvReader.Read([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)]), CsvFileRefusal.NotUtf8);
        Refused(CandidateCsvReader.Read(Encoding.Unicode.GetBytes(text)), CsvFileRefusal.NotUtf8);
    }

    [Fact]
    public void AC4_a_pdf_renamed_csv_is_not_utf8()
    {
        byte[] pdf = [.. "%PDF-1.7\n%"u8, 0xE2, 0xE3, 0xCF, 0xD3, .. "\n1 0 obj\n<< /Type /Catalog >>\nendobj\n"u8];

        Refused(CandidateCsvReader.Read(pdf), CsvFileRefusal.NotUtf8);
    }

    [Fact]
    public void AC4_an_unterminated_quote_is_refused_at_its_row()
    {
        Refused(Read(Heading + "\n" + Row + "\n\"Ayşe,a@example.test,,Email,Given,2026-12-01,2027-12-01\n" + Row), CsvFileRefusal.Damaged, 3);
    }

    [Theory]
    [InlineData("\"Ayşe\" Yılmaz,a@example.test,,Email,Given,2026-12-01,2027-12-01")]
    [InlineData("\"Ayşe\" ,a@example.test,,Email,Given,2026-12-01,2027-12-01")]
    public void AC4_text_after_a_closing_quote_is_refused_at_its_row(string row) =>
        Refused(Read(Heading + "\r\n" + Row + "\r\n\r\n" + row), CsvFileRefusal.Damaged, 4);

    [Fact]
    public void AC4_a_lone_carriage_return_outside_quotes_is_refused_at_its_row()
    {
        Refused(Read(Heading + "\r\n" + Row + "\r" + Row), CsvFileRefusal.Damaged, 2);
        Refused(Read(Heading + "\n" + Row + "\n" + Row + "\r"), CsvFileRefusal.Damaged, 3);
        Refused(Read(Heading + "\n" + Row + "\n\"Ayşe\"\r" + Row), CsvFileRefusal.Damaged, 3);
    }

    [Fact]
    public void AC4_a_field_of_1000_characters_is_read_and_one_of_1001_refuses_the_file_at_its_row()
    {
        string name = new('a', CandidateCsvReader.MaxFieldLength);
        Rows(Heading + "\n" + Row + "\n\"" + name + "\",a@example.test,,Email,Given,2026-12-01,2027-12-01")[1][ImportColumn.FullName].ShouldBe(name);
        Rows(Heading + "\n" + new string('ğ', 1000) + ",a@example.test,,Email,Given,2026-12-01,2027-12-01").Single()[ImportColumn.FullName]!.Length.ShouldBe(1000);
        Rows(Heading + "\n" + string.Concat(Enumerable.Repeat("😀", 1000)) + ",a@example.test,,Email,Given,2026-12-01,2027-12-01")
            .Single()[ImportColumn.FullName]!.EnumerateRunes().Count().ShouldBe(1000, "characters, not UTF-16 units");

        Refused(Read(Heading + "\n" + Row + "\n" + name + "b,a@example.test,,Email,Given,2026-12-01,2027-12-01"), CsvFileRefusal.FieldTooLong, 3);
        Refused(Read(Heading + "\n\"" + new string('"', 2 * (CandidateCsvReader.MaxFieldLength + 1)) + "\",a@example.test"), CsvFileRefusal.FieldTooLong, 2);
    }

    [Fact]
    public void AC4_500_candidate_rows_are_read_and_501_refuse_the_file()
    {
        string file500 = Heading + "\r\n" + string.Join("\r\n", Enumerable.Repeat(Row, 500)) + "\r\n";
        Rows(file500).Count.ShouldBe(500);
        Rows(Heading + "\n\n\n" + string.Join("\n\n", Enumerable.Repeat(Row, 500)) + "\n\n").Count.ShouldBe(500, "empty rows do not count");

        Refused(Read(file500 + Row), CsvFileRefusal.TooManyRows);
    }

    [Fact]
    public void AC4_a_file_over_1_MB_is_refused_and_1_MB_is_read()
    {
        byte[] exact = Bytes(Heading + "\n" + Row + "\n" + new string('\n', CandidateCsvReader.MaxBytes - Heading.Length - Encoding.UTF8.GetByteCount(Row) - 2));
        exact.Length.ShouldBe(CandidateCsvReader.MaxBytes);
        CandidateCsvReader.Read(exact).Refusal.ShouldBeNull();

        Refused(CandidateCsvReader.Read([.. exact, (byte)'\n']), CsvFileRefusal.TooLarge);
    }

    [Fact]
    public void Refusals_and_rows_name_no_value_in_their_text_form()
    {
        CsvReadResult result = Read(Heading + "\n" + Row);

        result.ToString().ShouldNotContain("Ayşe");
        result.Rows.Single().ToString().ShouldNotContain("Ayşe");
        result.Rows.Single().ToString().ShouldNotContain("example.test");
    }
}

/// <summary>
/// Spec 0022, plan Risks (Parser as an attack surface): hostile files are answered quickly and with bounded allocation —
/// a single pass, limits enforced while reading. Run one at a time after the parallel tests (B-144).
/// </summary>
[Collection(CsvReaderTimingCollection.Name)]
public sealed class CandidateCsvReaderHostileTests
{
    private const int Megabyte = CandidateCsvReader.MaxBytes;

    public static TheoryData<string, byte[], string?> Hostile => new()
    {
        { "1 MB of quotes", [.. Enumerable.Repeat((byte)'"', Megabyte)], "import.separator" },
        { "a heading then 1 MB of quotes", Body(_ => (byte)'"'), "import.field-too-long" },
        { "a heading then 1 MB of separators", Body(i => i % 2 == 0 ? (byte)'x' : (byte)','), null },
        { "a heading then one 1 MB quoted field", [.. Head(), (byte)'"', .. Enumerable.Repeat((byte)'a', Megabyte - Head().Length - 2), (byte)'"'], "import.field-too-long" },
        { "a heading then 100,000 empty lines", [.. Head(), .. Enumerable.Repeat((byte)'\n', 100_000)], "import.no-rows" },
        { "a heading then 1 MB of CRLF", Body(i => i % 2 == 0 ? (byte)'\r' : (byte)'\n'), "import.no-rows" },
        { "a heading then 1 MB of separator-only rows", Body(i => i % 8 == 7 ? (byte)'\n' : (byte)','), "import.no-rows" },
        { "1 MB of NUL bytes", new byte[Megabyte], "import.not-utf8" },
        { "a heading then 1 MB of NUL bytes", Body(_ => 0), "import.field-too-long" },
        { "a heading then 1 MB of rows with content past the eighth field", Body(i => i % 64 == 63 ? (byte)'\n' : i % 64 == 62 ? (byte)'x' : (byte)','), "import.too-many-rows" },
        { "a heading then 1 MB of doubled quotes in one field",[.. Head(), (byte)'"', .. Enumerable.Repeat((byte)'"', Megabyte - Head().Length - 1)], "import.field-too-long" },
    };

    private static byte[] Head() => Encoding.ASCII.GetBytes(CandidateCsvReaderTests.Heading + "\n");

    private static byte[] Body(Func<int, byte> at)
    {
        byte[] head = Head();
        byte[] file = new byte[Megabyte];
        head.CopyTo(file, 0);
        for (int i = head.Length; i < file.Length; i++)
        {
            file[i] = at(i);
        }

        return file;
    }

    [Theory]
    [MemberData(nameof(Hostile))]
    public void A_hostile_file_is_answered_in_under_200_ms_with_bounded_allocation(string shape, byte[] file, string? code)
    {
        _ = shape;
        CsvReadResult result = CandidateCsvReader.Read(file);
        if (code is null)
        {
            // One row of a million empty fields: a row, not a file refusal (its field count is the row rules' refusal).
            result.Refusal.ShouldBeNull();
            result.Rows.Single().FieldCount.ShouldBeGreaterThan(1000);
        }
        else
        {
            result.Refusal.ShouldBe(code);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        CandidateCsvReader.Read(file);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        allocated.ShouldBeLessThan(8L * Megabyte, "the decoded text (2 MB) and the limits' worth, never a copy per row or field");

        Support.Timing.Fastest(() => CandidateCsvReader.Read(file)).ShouldBeLessThan(TimeSpan.FromMilliseconds(200));
    }
}

/// <summary>The reader's timing cases run after the parallel tests of the assembly, one at a time (B-144).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CsvReaderTimingCollection
{
    public const string Name = "CSV reader timing";
}
