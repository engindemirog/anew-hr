using System.Globalization;

namespace AnewHr.Application.Features.Candidates;

/// <summary>
/// The calendar dates of spec 0010 (consent dates, retention end): "today" is the UTC date of the injected
/// clock (the organization has no time zone yet), and the bounds are two years either side. 29 February
/// maps to 28 February two years on (plan 0010, Risks). Dates travel as <c>yyyy-MM-dd</c>.
/// </summary>
public static class CandidateDates
{
    public const int YearsBack = 2;
    public const int YearsAhead = 2;

    public static DateOnly Today(TimeProvider timeProvider) => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    /// <summary>The earliest consent date accepted: exactly two years back.</summary>
    public static DateOnly EarliestConsent(DateOnly today) => today.AddYears(-YearsBack);

    /// <summary>The latest retention end accepted: exactly two years ahead.</summary>
    public static DateOnly LatestRetentionEnd(DateOnly today) => today.AddYears(YearsAhead);

    public static bool TryParse(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>
    /// A date of an import file (spec 0022, Clarify, The file's columns): <c>yyyy-MM-dd</c> or <c>dd.MM.yyyy</c> (the form a
    /// spreadsheet set to Turkish writes), each with exactly its digits; any other form — slashes, one-digit parts, a time
    /// of day, a serial number — is not a date.
    /// </summary>
    public static bool TryParseImport(string value, out DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(value);
        date = default;
        if (value.Length != 10 || !value.All(c => char.IsAsciiDigit(c) || c is '-' or '.'))
        {
            return false;
        }

        return (value[4] == '-' && value[7] == '-' && value.Count(c => c == '-') == 2 && TryParse(value, out date))
            || (value[2] == '.' && value[5] == '.' && value.Count(c => c == '.') == 2
                && DateOnly.TryParseExact(value, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date));
    }

    public static DateOnly Parse(string value) =>
        TryParse(value, out DateOnly date) ? date : throw new ArgumentException("Not a yyyy-MM-dd date; the validator refuses it first.", nameof(value));
}
