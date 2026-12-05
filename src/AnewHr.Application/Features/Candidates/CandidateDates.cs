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

    public static DateOnly Parse(string value) =>
        TryParse(value, out DateOnly date) ? date : throw new ArgumentException("Not a yyyy-MM-dd date; the validator refuses it first.", nameof(value));
}
