using System.Globalization;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// Spec 0008, Clarify (Business id): <c>POZ-&lt;year&gt;-&lt;number&gt;</c>, the number with at least three
/// digits, growing past 999 (<c>POZ-2026-1000</c>) rather than refusing a thousandth position.
/// </summary>
public static class PositionBusinessId
{
    public const string Prefix = "POZ";

    /// <summary>The longest id the column holds: prefix, a four-digit year and a ten-digit number.</summary>
    public const int MaxLength = 20;

    public static string Format(int year, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{year:0000}-{number:000}");
    }
}
