using System.Globalization;
using System.Text;

namespace AnewHr.Application.Features.Pipeline;

/// <summary>The separator the person chose for an export (spec 0021, Clarify, Encoding and separator).</summary>
public enum CsvSeparator
{
    Comma,
    Semicolon,
}

/// <summary>
/// Writes a position's applications as a CSV file (spec 0021, Requirements 2–4; S2, S3): UTF-8 with a byte-order
/// mark, one heading row, one row per given card in the given order, the nine columns of the spec's Clarify, RFC 4180
/// quoting and CRLF row ends. Pure: no clock, no store, no culture — dates are the UTC date as <c>yyyy-MM-dd</c>.
/// <para>Every cell passes <see cref="Cell"/>, which puts a leading <c>'</c> before a formula start (OWASP CSV
/// injection), so a column added later cannot skip the guard. The row holds only what <see cref="PipelineCardView"/>
/// holds — ids, a stage, a reason, dates — plus the position's business id and title; no name, contact data or free
/// text exists here to be written.</para>
/// </summary>
public static class PipelineCsv
{
    /// <summary>The column headings' keys, in the file's order (spec 0021, Clarify, What one export holds).</summary>
    public static readonly IReadOnlyList<string> HeadingKeys =
    [
        "export.file.position",
        "export.file.positionTitle",
        "export.file.application",
        "export.file.stage",
        "export.file.status",
        "export.file.archiveReason",
        "export.file.appliedOn",
        "export.file.inStageSince",
        "export.file.archivedOn",
    ];

    public const string ActiveKey = "export.file.active";

    public const string ArchivedKey = "export.file.archived";

    /// <summary>
    /// The characters a spreadsheet may read as the start of a formula, the full-width forms included (spec 0021,
    /// Clarify, Spreadsheet safety): <c>= + - @</c>, tab, carriage return, <c>＝ ＋ － ＠</c>.
    /// </summary>
    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r', '＝', '＋', '－', '＠'];

    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    /// <summary>The whole file: the byte-order mark, the heading row and one row per card, each ending with CRLF.</summary>
    /// <param name="text">The product text of a key in the person's language, with the product's fallback (never a raw key).</param>
    public static byte[] Write(CsvSeparator separator, Func<string, string> text, string positionBusinessId, string positionTitle, IEnumerable<PipelineCardView> cards)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(cards);
        char by = separator switch
        {
            CsvSeparator.Comma => ',',
            CsvSeparator.Semicolon => ';',
            _ => throw new ArgumentOutOfRangeException(nameof(separator)),
        };

        var file = new StringBuilder();
        AppendRow(file, by, HeadingKeys.Select(text));
        foreach (PipelineCardView card in cards)
        {
            AppendRow(file, by,
            [
                positionBusinessId,
                positionTitle,
                card.CandidateBusinessId,
                text($"applicationStage.{card.Stage}"),
                text(card.Archived ? ArchivedKey : ActiveKey),
                card.ArchiveReason is { } reason ? text($"archiveReason.{reason}") : string.Empty,
                Day(card.AppliedAt),
                Day(card.InStageSince),
                card.ArchivedAt is { } archivedAt ? Day(archivedAt) : string.Empty,
            ]);
        }

        byte[] preamble = Utf8WithBom.GetPreamble();
        byte[] body = Utf8WithBom.GetBytes(file.ToString());
        return [.. preamble, .. body];
    }

    /// <summary>
    /// One cell as written: a formula start gets a leading <c>'</c>; then a cell holding the separator, a double quote,
    /// a line feed or a carriage return is quoted with inner quotes doubled (RFC 4180). Anything else is written as is.
    /// </summary>
    public static string Cell(string value, char separator)
    {
        ArgumentNullException.ThrowIfNull(value);
        string guarded = value.Length > 0 && FormulaStarts.Contains(value[0]) ? "'" + value : value;
        return guarded.AsSpan().IndexOfAny([separator, '"', '\n', '\r']) >= 0
            ? "\"" + guarded.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : guarded;
    }

    private static void AppendRow(StringBuilder file, char separator, IEnumerable<string> cells)
    {
        file.AppendJoin(separator, cells.Select(c => Cell(c, separator)));
        file.Append("\r\n");
    }

    /// <summary>The UTC calendar date, as everywhere in the product until organizations have a time zone.</summary>
    private static string Day(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
