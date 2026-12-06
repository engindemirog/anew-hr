using AnewHr.Application.Common.Csv;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Candidates.Import;

/// <summary>Why a row was refused (spec 0022, AC-2, AC-3): sent by name, translated by the web app; never a value.</summary>
public enum ImportReason
{
    /// <summary>The row holds more or fewer fields than the heading.</summary>
    FieldCount,

    /// <summary>A control character (line breaks included), a bidirectional formatting character or a byte-order mark.</summary>
    Character,

    /// <summary>A name or e-mail starting with a formula character.</summary>
    Formula,

    Required,
    TooLong,
    Email,

    /// <summary>Neither an e-mail nor a phone.</summary>
    ContactRequired,
    Phone,
    Source,

    /// <summary>Not <c>Given</c> or <c>NotGiven</c> (<c>Withdrawn</c> included).</summary>
    ConsentStatus,

    /// <summary>Not a <c>YYYY-MM-DD</c> or <c>DD.MM.YYYY</c> date.</summary>
    Date,
    DateFuture,
    DateTooOld,

    /// <summary>A consent date with <c>NotGiven</c>.</summary>
    DateNotAllowed,
    RetentionTooSoon,
    RetentionTooLate,

    /// <summary>Another row of the file has the same e-mail or phone.</summary>
    DuplicateInFile,

    /// <summary>A candidate of the organization already has this e-mail or phone.</summary>
    OnFile,
}

/// <summary>
/// One refused row and column (column empty for a row-level refusal: its field count). Holds no string at all, so no value
/// of the file can reach an answer, a log line or the dialog through it (S2, S3).
/// </summary>
public sealed record ImportRefusal(int Row, ImportColumn? Column, ImportReason Reason);

/// <summary>A row that passed every rule: the values to record, trimmed, the apostrophe guard removed.</summary>
public sealed record ImportCandidateRow(
    int Number,
    string FullName,
    string? Email,
    string? Phone,
    CandidateSource Source,
    ConsentStatus ConsentStatus,
    DateOnly? ConsentDate,
    DateOnly RetentionEndsOn)
{
    /// <summary>Personal data: the text form names the row only.</summary>
    public override string ToString() => $"{nameof(ImportCandidateRow)} {{ Number = {Number} }}";
}

/// <summary>
/// The row rules of an import (spec 0022, Clarify; AC-2, AC-3): spec 0010's field rules, the character and formula rules,
/// the import's date forms and code values in any letter case, and duplicates inside the file; the match against the
/// organization's candidates is added by the handler (<see cref="ImportRowsResult.AddOnFile"/>). Pure: today comes in.
/// <para>Per column: the raw field's characters first (before trimming, so a line break at the edge is still seen), then
/// trimmed, then one apostrophe before a formula character removed (<see cref="CsvFormula.Unguarded"/>), then the
/// formula rule for name and e-mail, then the field's own rules. A value that fails its own rule is not checked for
/// duplicates.</para>
/// </summary>
public static class CandidateImportRows
{
    public static ImportRowsResult Check(IReadOnlyList<CsvRow> rows, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var result = new ImportRowsResult();
        foreach (CsvRow row in rows)
        {
            result.Add(CheckRow(row, today));
        }

        result.FindDuplicatesInFile();
        return result;
    }

    /// <summary>The phone as compared for duplicates: its digits only.</summary>
    public static string PhoneDigits(string phone) => string.Concat(phone.Where(char.IsAsciiDigit));

    internal static RowCheck CheckRow(CsvRow row, DateOnly today)
    {
        var check = new RowCheck(row.Number);
        if (row.FieldCount != ImportColumns.Keys.Count)
        {
            check.Refuse(null, ImportReason.FieldCount);
            return check;
        }

        string? name = Field(row, ImportColumn.FullName, check);
        string? email = Field(row, ImportColumn.Email, check);
        string? phone = Field(row, ImportColumn.Phone, check);
        string? source = Field(row, ImportColumn.Source, check);
        string? consent = Field(row, ImportColumn.ConsentStatus, check);
        string? consentDate = Field(row, ImportColumn.ConsentDate, check);
        string? retention = Field(row, ImportColumn.RetentionEnd, check);

        if (name is not null)
        {
            if (CsvFormula.StartsWithFormula(name))
            {
                check.Refuse(ImportColumn.FullName, ImportReason.Formula);
            }
            else if (name.Length == 0)
            {
                check.Refuse(ImportColumn.FullName, ImportReason.Required);
            }
            else if (name.Length > Candidate.FullNameMaxLength)
            {
                check.Refuse(ImportColumn.FullName, ImportReason.TooLong);
            }
        }

        if (email is not null && phone is not null && email.Length == 0 && phone.Length == 0)
        {
            check.Refuse(ImportColumn.Email, ImportReason.ContactRequired);
        }
        else if (email is { Length: > 0 })
        {
            if (CsvFormula.StartsWithFormula(email))
            {
                check.Refuse(ImportColumn.Email, ImportReason.Formula);
            }
            else if (email.Length > Candidate.EmailMaxLength)
            {
                check.Refuse(ImportColumn.Email, ImportReason.TooLong);
            }
            else if (!CandidateContentRules.IsEmail(email))
            {
                check.Refuse(ImportColumn.Email, ImportReason.Email);
            }
            else
            {
                check.EmailKey = EmailKey.Of(email);
            }
        }

        if (phone is { Length: > 0 })
        {
            if (!CandidateContentRules.IsPhone(phone))
            {
                check.Refuse(ImportColumn.Phone, ImportReason.Phone);
            }
            else
            {
                check.PhoneDigits = PhoneDigits(phone);
            }
        }

        CandidateSource? parsedSource = null;
        if (source is not null)
        {
            parsedSource = source.Length == 0 ? Refuse<CandidateSource>(check, ImportColumn.Source, ImportReason.Required)
                : Named<CandidateSource>(source) ?? Refuse<CandidateSource>(check, ImportColumn.Source, ImportReason.Source);
        }

        ConsentStatus? parsedConsent = null;
        if (consent is not null)
        {
            parsedConsent = consent.Length == 0 ? Refuse<ConsentStatus>(check, ImportColumn.ConsentStatus, ImportReason.Required)
                : Named<ConsentStatus>(consent) is { } named and not Domain.Recruiting.ConsentStatus.Withdrawn ? named
                : Refuse<ConsentStatus>(check, ImportColumn.ConsentStatus, ImportReason.ConsentStatus);
        }

        DateOnly? parsedConsentDate = null;
        if (consentDate is not null && parsedConsent == Domain.Recruiting.ConsentStatus.Given)
        {
            parsedConsentDate = Date(consentDate, check, ImportColumn.ConsentDate) is not { } date ? null
                : date > today ? Refuse(check, ImportColumn.ConsentDate, ImportReason.DateFuture)
                : date < CandidateDates.EarliestConsent(today) ? Refuse(check, ImportColumn.ConsentDate, ImportReason.DateTooOld)
                : date;
        }
        else if (consentDate is { Length: > 0 } && parsedConsent == Domain.Recruiting.ConsentStatus.NotGiven)
        {
            check.Refuse(ImportColumn.ConsentDate, ImportReason.DateNotAllowed);
        }

        DateOnly? parsedRetention = null;
        if (retention is not null)
        {
            parsedRetention = Date(retention, check, ImportColumn.RetentionEnd) is not { } date ? null
                : date <= today ? Refuse(check, ImportColumn.RetentionEnd, ImportReason.RetentionTooSoon)
                : date > CandidateDates.LatestRetentionEnd(today) ? Refuse(check, ImportColumn.RetentionEnd, ImportReason.RetentionTooLate)
                : date;
        }

        if (check.Refusals.Count == 0)
        {
            check.Candidate = new ImportCandidateRow(
                row.Number,
                name!,
                email!.Length == 0 ? null : email,
                phone!.Length == 0 ? null : phone,
                parsedSource!.Value,
                parsedConsent!.Value,
                parsedConsentDate,
                parsedRetention!.Value);
        }

        return check;
    }

    /// <summary>
    /// The field as the rules read it: refused (null) when its raw text holds a forbidden character; otherwise trimmed and
    /// with spec 0021's apostrophe guard removed.
    /// </summary>
    private static string? Field(CsvRow row, ImportColumn column, RowCheck check)
    {
        string raw = row[column]!;
        if (raw.Any(IsForbidden))
        {
            check.Refuse(column, ImportReason.Character);
            return null;
        }

        return CsvFormula.Unguarded(raw.Trim());
    }

    /// <summary>
    /// A control character (C0 with NUL, DEL, C1), a bidirectional formatting character (U+202A–U+202E, U+2066–U+2069)
    /// or a byte-order mark (Clarify, Characters). Written as escapes: an editor or formatter can drop an invisible
    /// literal without anyone seeing it (review round 1, I-1).
    /// </summary>
    internal static bool IsForbidden(char c) => char.IsControl(c) || c is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\uFEFF';

    /// <summary>An enum value by its exact name in any letter case (no number, no other spelling).</summary>
    private static T? Named<T>(string value)
        where T : struct, Enum
    {
        foreach (T named in Enum.GetValues<T>())
        {
            if (string.Equals(value, named.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return named;
            }
        }

        return null;
    }

    private static DateOnly? Date(string value, RowCheck check, ImportColumn column)
    {
        if (value.Length == 0)
        {
            return Refuse(check, column, ImportReason.Required);
        }

        return CandidateDates.TryParseImport(value, out DateOnly date) ? date : Refuse(check, column, ImportReason.Date);
    }

    private static T? Refuse<T>(RowCheck check, ImportColumn column, ImportReason reason)
        where T : struct
    {
        check.Refuse(column, reason);
        return null;
    }

    private static DateOnly? Refuse(RowCheck check, ImportColumn column, ImportReason reason) => Refuse<DateOnly>(check, column, reason);

    /// <summary>One row's outcome: its refusals, the contact keys that passed their own rule, and the candidate when valid.</summary>
    internal sealed class RowCheck(int number)
    {
        public int Number { get; } = number;

        public List<ImportRefusal> Refusals { get; } = [];

        public string? EmailKey { get; set; }

        public string? PhoneDigits { get; set; }

        public ImportCandidateRow? Candidate { get; set; }

        public void Refuse(ImportColumn? column, ImportReason reason)
        {
            Refusals.Add(new ImportRefusal(Number, column, reason));
            Candidate = null;
        }
    }
}

/// <summary>
/// The rows of an import after the row rules: every refusal in row order and, within a row, in column order (a row-level
/// refusal first), and the candidates to create when nothing was refused.
/// </summary>
public sealed class ImportRowsResult
{
    private readonly List<CandidateImportRows.RowCheck> rows = [];

    /// <summary>The e-mail keys (letter case ignored) of every e-mail that passed its own rule and is not repeated in the file.</summary>
    public IReadOnlyList<string> EmailKeys => [.. rows.Where(r => r.EmailKey is not null && !Refused(r, ImportColumn.Email)).Select(r => r.EmailKey!).Distinct(StringComparer.Ordinal)];

    /// <summary>The phone digits of every phone that passed its own rule and is not repeated in the file.</summary>
    public IReadOnlyList<string> PhoneDigits => [.. rows.Where(r => r.PhoneDigits is not null && !Refused(r, ImportColumn.Phone)).Select(r => r.PhoneDigits!).Distinct(StringComparer.Ordinal)];

    public IReadOnlyList<ImportRefusal> Refusals =>
        [.. rows.SelectMany(r => r.Refusals).OrderBy(r => r.Row).ThenBy(r => r.Column is { } column ? (int)column : -1)];

    /// <summary>The candidates in row order; empty unless every row passed.</summary>
    public IReadOnlyList<ImportCandidateRow> Candidates => rows.Any(r => r.Refusals.Count > 0) ? [] : [.. rows.Select(r => r.Candidate!)];

    public int RowCount => rows.Count;

    /// <summary>
    /// Refuses every row whose e-mail key or phone digits belong to a candidate already on file in the organization (spec
    /// 0022, Clarify, Duplicates): <paramref name="emailKeys"/> and <paramref name="phoneDigits"/> are the matches found.
    /// </summary>
    public void AddOnFile(IReadOnlySet<string> emailKeys, IReadOnlySet<string> phoneDigits)
    {
        ArgumentNullException.ThrowIfNull(emailKeys);
        ArgumentNullException.ThrowIfNull(phoneDigits);
        foreach (CandidateImportRows.RowCheck row in rows)
        {
            if (row.EmailKey is { } email && !Refused(row, ImportColumn.Email) && emailKeys.Contains(email))
            {
                row.Refuse(ImportColumn.Email, ImportReason.OnFile);
            }

            if (row.PhoneDigits is { } phone && !Refused(row, ImportColumn.Phone) && phoneDigits.Contains(phone))
            {
                row.Refuse(ImportColumn.Phone, ImportReason.OnFile);
            }
        }
    }

    internal void Add(CandidateImportRows.RowCheck row) => rows.Add(row);

    /// <summary>Every row sharing an e-mail key or phone digits with another row is refused on that column.</summary>
    internal void FindDuplicatesInFile()
    {
        foreach (var group in rows.Where(r => r.EmailKey is not null).GroupBy(r => r.EmailKey!, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            foreach (CandidateImportRows.RowCheck row in group)
            {
                row.Refuse(ImportColumn.Email, ImportReason.DuplicateInFile);
            }
        }

        foreach (var group in rows.Where(r => r.PhoneDigits is not null).GroupBy(r => r.PhoneDigits!, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            foreach (CandidateImportRows.RowCheck row in group)
            {
                row.Refuse(ImportColumn.Phone, ImportReason.DuplicateInFile);
            }
        }
    }

    private static bool Refused(CandidateImportRows.RowCheck row, ImportColumn column) => row.Refusals.Any(r => r.Column == column);
}
