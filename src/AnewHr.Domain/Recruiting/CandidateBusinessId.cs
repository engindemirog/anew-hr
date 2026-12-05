using System.Globalization;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// Spec 0010, Clarify (Business id): <c>A-&lt;number&gt;</c>, the next number in the organization, with at
/// least four digits, growing past 9999 (<c>A-10000</c>) rather than refusing. Not per year.
/// </summary>
public static class CandidateBusinessId
{
    public const string Prefix = "A";

    /// <summary>The longest id the column holds: the prefix, the dash and a ten-digit number.</summary>
    public const int MaxLength = 16;

    public static string Format(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{number:0000}");
    }
}
