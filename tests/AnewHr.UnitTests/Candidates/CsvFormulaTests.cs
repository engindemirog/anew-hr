using System.Text;
using AnewHr.Application.Common.Csv;
using AnewHr.Application.Features.Candidates.Import;
using AnewHr.Application.Features.Pipeline;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>
/// Plan 0022, A-1 (spec 0022, Clarify, Formulas; AC-1, AC-2): one formula list for spec 0021's writer and this spec's
/// reader. What the writer guards, the reader's apostrophe rule gives back exactly; any other leading apostrophe stays.
/// </summary>
public sealed class CsvFormulaTests
{
    [Fact]
    public void The_list_is_spec_0021_s_ten_characters()
    {
        CsvFormula.Starts.ShouldBe(['=', '+', '-', '@', '\t', '\r', '＝', '＋', '－', '＠']);
    }

    [Theory]
    [InlineData("=1+1", true)]
    [InlineData("＠SUM(A1)", true)]
    [InlineData("\tx", true)]
    [InlineData("'=1", false)]
    [InlineData("Ayşe", false)]
    [InlineData("", false)]
    public void StartsWithFormula_reads_the_first_character_only(string value, bool expected) =>
        CsvFormula.StartsWithFormula(value).ShouldBe(expected);

    [Theory]
    [InlineData("'+90 555 111 22 33", "+90 555 111 22 33")]
    [InlineData("'=HYPERLINK(1)", "=HYPERLINK(1)")]
    [InlineData("'－1", "－1")]
    [InlineData("'Arcy", "'Arcy")]
    [InlineData("''=1", "''=1")]
    [InlineData("'", "'")]
    [InlineData("O'Brien", "O'Brien")]
    public void Unguarded_removes_one_apostrophe_before_a_formula_start_only(string value, string expected) =>
        CsvFormula.Unguarded(value).ShouldBe(expected);

    [Fact]
    public void Every_character_the_writer_guards_comes_back_through_the_reader_exactly()
    {
        foreach (char start in CsvFormula.Starts)
        {
            string value = start + "1 2";
            string cell = PipelineCsv.Cell(value, ',');
            cell.ShouldContain("'" + start);

            // The cell as a field of an import file, read back and unguarded as the row rules do.
            string file = CandidateCsvReaderTests.Heading + "\r\n" + cell + ",a@example.test,,Email,Given,2026-12-01,2027-12-01\r\n";
            CsvReadResult read = CandidateCsvReader.Read(Encoding.UTF8.GetBytes(file));
            read.Refusal.ShouldBeNull();
            CsvFormula.Unguarded(read.Rows.Single()[ImportColumn.FullName]!).ShouldBe(value, $"U+{(int)start:X4}");
        }
    }

    [Fact]
    public void The_export_writes_the_same_bytes_as_before_the_list_moved()
    {
        // Spec 0021's own cases (PipelineCsvTests, unchanged) still pass; this pins the move itself.
        PipelineCsv.Cell("=1", ',').ShouldBe("'=1");
        PipelineCsv.Cell("\r1", ',').ShouldBe("\"'\r1\"");
        PipelineCsv.Cell("1=", ',').ShouldBe("1=");
    }
}
