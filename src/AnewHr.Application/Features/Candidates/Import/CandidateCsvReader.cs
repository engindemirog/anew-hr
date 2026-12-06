using System.Text;

namespace AnewHr.Application.Features.Candidates.Import;

/// <summary>The seven columns of an import file, in the order spec 0022's Clarify lists them (and refusals are listed in).</summary>
public enum ImportColumn
{
    FullName,
    Email,
    Phone,
    Source,
    ConsentStatus,
    ConsentDate,
    RetentionEnd,
}

public static class ImportColumns
{
    /// <summary>The fixed heading keys, by <see cref="ImportColumn"/> (spec 0022, Clarify, The file's columns).</summary>
    public static readonly IReadOnlyList<string> Keys = ["full_name", "email", "phone", "source", "consent_status", "consent_date", "retention_end"];

    public static string Key(this ImportColumn column) => Keys[(int)column];
}

/// <summary>Why a whole file is refused (spec 0022, Clarify, Limits and Parser hardening): a stable code, never a value.</summary>
public static class CsvFileRefusal
{
    /// <summary>The file has no bytes, or only a byte-order mark.</summary>
    public const string Empty = "import.empty";

    /// <summary>Over 1 MB.</summary>
    public const string TooLarge = "import.too-large";

    /// <summary>Not valid UTF-8 (a Windows code page, UTF-16, a binary file); a NUL byte in the heading row marks UTF-16 without a byte-order mark.</summary>
    public const string NotUtf8 = "import.not-utf8";

    /// <summary>The heading row holds both separators or neither.</summary>
    public const string Separator = "import.separator";

    /// <summary>A heading is missing, unknown or repeated.</summary>
    public const string Headings = "import.headings";

    /// <summary>An unterminated quote, text after a closing quote, or a lone carriage return outside quotes (with its row).</summary>
    public const string Damaged = "import.damaged";

    /// <summary>A field over 1,000 characters (with its row).</summary>
    public const string FieldTooLong = "import.field-too-long";

    /// <summary>A heading and no candidate row.</summary>
    public const string NoRows = "import.no-rows";

    /// <summary>More than 500 candidate rows.</summary>
    public const string TooManyRows = "import.too-many-rows";
}

/// <summary>
/// One candidate row as read: its number as a spreadsheet counts it (the heading is row 1, empty rows counted), the
/// number of fields it held, and its fields in <see cref="ImportColumn"/> order (null where the row held too few).
/// </summary>
public sealed record CsvRow(int Number, int FieldCount, IReadOnlyList<string?> Fields)
{
    /// <summary>Personal data: the text form names the row only.</summary>
    public override string ToString() => $"{nameof(CsvRow)} {{ Number = {Number}, FieldCount = {FieldCount} }}";

    public string? this[ImportColumn column] => Fields[(int)column];
}

/// <summary>Either a file refusal (a code and, where the rule names one, a row) or the file's candidate rows.</summary>
public sealed record CsvReadResult(string? Refusal, int? RefusalRow, IReadOnlyList<CsvRow> Rows)
{
    public static CsvReadResult Refused(string code, int? row = null) => new(code, row, []);

    /// <summary>The rows hold personal data: the text form names the counts only.</summary>
    public override string ToString() => $"{nameof(CsvReadResult)} {{ Refusal = {Refusal}, RefusalRow = {RefusalRow}, Rows = {Rows.Count} }}";
}

/// <summary>
/// Reads an import file (spec 0022, Clarify, Parser hardening; S3, S4): bytes in, a refusal or the rows out. Pure — no
/// I/O, no clock — and read as data only, never evaluated. Strict UTF-8 (a byte-order mark is skipped), the separator
/// detected from the heading row, exactly the seven headings once each (trimmed, any letter case, any order), then a
/// single pass of an RFC 4180 state machine: quoted fields, doubled quotes, CRLF or LF row ends; an unterminated quote,
/// text after a closing quote and a lone CR outside quotes refuse the file at their row. The limits are enforced while
/// reading — a field over 1,000 characters or a 501st candidate row stops the pass — so the work is linear in the input
/// and the memory held is bounded by the limits, whatever the file holds. No regular expression touches the content.
/// Empty rows (no field, or every field blank, the fields past the seventh included) are skipped and keep their number.
/// The file's name and type are never seen here: content decides.
/// </summary>
public static class CandidateCsvReader
{
    public const int MaxBytes = 1024 * 1024;

    public const int MaxRows = 500;

    /// <summary>The longest field accepted, in characters (Unicode scalar values).</summary>
    public const int MaxFieldLength = 1000;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private enum State
    {
        FieldStart,
        Unquoted,
        Quoted,
        QuoteInQuoted,
    }

    public static CsvReadResult Read(ReadOnlySpan<byte> file)
    {
        if (file.Length > MaxBytes)
        {
            return CsvReadResult.Refused(CsvFileRefusal.TooLarge);
        }

        if (file.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            file = file[3..];
        }

        if (file.IsEmpty)
        {
            return CsvReadResult.Refused(CsvFileRefusal.Empty);
        }

        if (LooksLikeUtf16(file))
        {
            return CsvReadResult.Refused(CsvFileRefusal.NotUtf8);
        }

        string text;
        try
        {
            text = StrictUtf8.GetString(file);
        }
        catch (DecoderFallbackException)
        {
            return CsvReadResult.Refused(CsvFileRefusal.NotUtf8);
        }

        int headingEnd = text.AsSpan().IndexOfAny('\r', '\n');
        ReadOnlySpan<char> headingLine = headingEnd < 0 ? text : text.AsSpan(0, headingEnd);
        bool comma = headingLine.Contains(',');
        bool semicolon = headingLine.Contains(';');
        if (comma == semicolon)
        {
            return CsvReadResult.Refused(CsvFileRefusal.Separator);
        }

        return new Pass(text, comma ? ',' : ';').Run();
    }

    /// <summary>
    /// A NUL byte in the heading row (after any leading blank lines) marks a UTF-16 or UTF-32 file without a byte-order
    /// mark: its headings are ASCII, and in those encodings every ASCII character carries a NUL byte. A NUL byte further
    /// on is valid UTF-8 and reaches the row rules as a control character, refused at its row and column (VERIFY round
    /// 1, F-2). A file of NUL bytes only is not text.
    /// </summary>
    private static bool LooksLikeUtf16(ReadOnlySpan<byte> file)
    {
        int start = file.IndexOfAnyExcept((byte)'\r', (byte)'\n', (byte)0);
        if (start < 0)
        {
            return file.Contains((byte)0);
        }

        int end = file[start..].IndexOf((byte)'\n');
        return (end < 0 ? file : file[..(start + end)]).Contains((byte)0);
    }

    /// <summary>One pass over the text; holds at most one row's fields (up to eight) and the accepted rows.</summary>
    private sealed class Pass(string text, char separator)
    {
        /// <summary>Fields kept per row: one more than the columns, enough to know a row is too long without holding it.</summary>
        private const int KeptFields = 8;

        private readonly List<CsvRow> rows = [];
        private readonly string?[] fields = new string?[KeptFields];
        private readonly StringBuilder field = new();
        private int[]? columnOf;
        private int fieldCount;
        private bool rowHasContent;
        private int fieldLength;
        private int rowNumber = 1;

        public CsvReadResult Run()
        {
            State state = State.FieldStart;
            bool rowStarted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (state)
                {
                    case State.Quoted:
                        if (c == '"')
                        {
                            state = State.QuoteInQuoted;
                        }
                        else if (!Append(c))
                        {
                            return CsvReadResult.Refused(CsvFileRefusal.FieldTooLong, rowNumber);
                        }

                        continue;
                    case State.QuoteInQuoted:
                        if (c == '"')
                        {
                            if (!Append('"'))
                            {
                                return CsvReadResult.Refused(CsvFileRefusal.FieldTooLong, rowNumber);
                            }

                            state = State.Quoted;
                            continue;
                        }

                        if (c != separator && c != '\r' && c != '\n')
                        {
                            return CsvReadResult.Refused(CsvFileRefusal.Damaged, rowNumber);
                        }

                        break;
                    case State.FieldStart when c == '"':
                        state = State.Quoted;
                        rowStarted = true;
                        continue;
                    default:
                        break;
                }

                // Outside quotes: a separator ends the field, CRLF or LF ends the row, a lone CR is damage.
                if (c == separator)
                {
                    EndField();
                    state = State.FieldStart;
                    rowStarted = true;
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r')
                    {
                        if (i + 1 >= text.Length || text[i + 1] != '\n')
                        {
                            return CsvReadResult.Refused(CsvFileRefusal.Damaged, rowNumber);
                        }

                        i++;
                    }

                    if (EndRow(rowStarted || state != State.FieldStart) is { } refusal)
                    {
                        return refusal;
                    }

                    state = State.FieldStart;
                    rowStarted = false;
                }
                else
                {
                    if (!Append(c))
                    {
                        return CsvReadResult.Refused(CsvFileRefusal.FieldTooLong, rowNumber);
                    }

                    state = State.Unquoted;
                    rowStarted = true;
                }
            }

            if (state == State.Quoted)
            {
                return CsvReadResult.Refused(CsvFileRefusal.Damaged, rowNumber);
            }

            // The last row needs no row end; a file ending with one has no further row.
            if ((rowStarted || state != State.FieldStart) && EndRow(true) is { } last)
            {
                return last;
            }

            if (columnOf is null)
            {
                return CsvReadResult.Refused(CsvFileRefusal.Headings);
            }

            return rows.Count == 0 ? CsvReadResult.Refused(CsvFileRefusal.NoRows) : new CsvReadResult(null, null, rows);
        }

        /// <summary>Adds a character to the field; false once the field is over the limit (a low surrogate is part of its pair).</summary>
        private bool Append(char c)
        {
            if (!char.IsLowSurrogate(c) && ++fieldLength > MaxFieldLength)
            {
                return false;
            }

            field.Append(c);
            return true;
        }

        private void EndField()
        {
            if (fieldCount < KeptFields)
            {
                fields[fieldCount] = field.ToString();
            }

            // Every field counts, kept or not: a row whose only content is past the kept fields is not empty (review L-1).
            rowHasContent = rowHasContent || HasNonWhiteSpace(field);
            fieldCount++;
            field.Clear();
            fieldLength = 0;
        }

        private static bool HasNonWhiteSpace(StringBuilder value)
        {
            foreach (ReadOnlyMemory<char> chunk in value.GetChunks())
            {
                foreach (char c in chunk.Span)
                {
                    if (!char.IsWhiteSpace(c))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Ends a row: the heading row maps the columns; an empty row is skipped; any other row is kept.</summary>
        private CsvReadResult? EndRow(bool hasContent)
        {
            if (hasContent)
            {
                EndField();
            }
            else
            {
                field.Clear();
                fieldLength = 0;
            }

            int count = fieldCount;
            bool empty = !rowHasContent;
            fieldCount = 0;
            rowHasContent = false;
            int number = rowNumber++;
            if (columnOf is null)
            {
                columnOf = Headings(count);
                return columnOf is null ? CsvReadResult.Refused(CsvFileRefusal.Headings) : null;
            }

            if (empty)
            {
                return null;
            }

            if (rows.Count == MaxRows)
            {
                return CsvReadResult.Refused(CsvFileRefusal.TooManyRows);
            }

            var values = new string?[ImportColumns.Keys.Count];
            for (int column = 0; column < values.Length; column++)
            {
                int at = columnOf[column];
                values[column] = at < Math.Min(count, KeptFields) ? fields[at] : null;
            }

            rows.Add(new CsvRow(number, count, values));
            return null;
        }

        /// <summary>The field index of each column, or null when a heading is missing, unknown or repeated.</summary>
        private int[]? Headings(int count)
        {
            if (count != ImportColumns.Keys.Count)
            {
                return null;
            }

            int[] at = [.. Enumerable.Repeat(-1, count)];
            for (int f = 0; f < count; f++)
            {
                string key = fields[f]!.Trim().ToLowerInvariant();
                int column = IndexOf(key);
                if (column < 0 || at[column] >= 0)
                {
                    return null;
                }

                at[column] = f;
            }

            return at;
        }

        private static int IndexOf(string key)
        {
            for (int column = 0; column < ImportColumns.Keys.Count; column++)
            {
                if (string.Equals(ImportColumns.Keys[column], key, StringComparison.Ordinal))
                {
                    return column;
                }
            }

            return -1;
        }
    }
}
