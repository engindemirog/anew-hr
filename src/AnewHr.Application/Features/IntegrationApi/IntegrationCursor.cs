using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace AnewHr.Application.Features.IntegrationApi;

/// <summary>
/// The continuation markers of the integration API's lists (spec 0023, Clarify, Pages; AC-3, AC-4): keyset positions,
/// base64url-encoded, so following them returns every item once in order even while items are added.
/// <list type="bullet">
/// <item>positions: <c>p1.&lt;year&gt;.&lt;number&gt;</c> — the last business id's parts;</item>
/// <item>applications: <c>a1.&lt;position business id&gt;.&lt;applied ticks&gt;.&lt;application id&gt;</c> — bound to its position
/// (plan amendment A-12), so a marker of one position's list is refused on another's.</item>
/// </list>
/// Anything else — malformed, another list's, another position's — is refused (400).
/// </summary>
public static class IntegrationCursor
{
    public const string Invalid = "integration.cursor-invalid";

    public static string ForPosition(int year, int number) => Encode($"p1.{year.ToString(CultureInfo.InvariantCulture)}.{number.ToString(CultureInfo.InvariantCulture)}");

    public static string ForApplication(string positionBusinessId, DateTimeOffset appliedAt, Guid applicationId) =>
        Encode($"a1.{positionBusinessId}.{appliedAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}.{applicationId:N}");

    public static bool TryReadPosition(string? marker, out (int Year, int Number) after)
    {
        after = default;
        if (Decode(marker) is not { } text || text.Split('.') is not ["p1", var year, var number]
            || !TryNumber(year, out int y) || !TryNumber(number, out int n) || ForPosition(y, n) != marker)
        {
            return false;
        }

        after = (y, n);
        return true;
    }

    /// <summary>Reads an applications marker; whether it was issued for the asked position is the caller's check.</summary>
    public static bool TryReadApplication(string? marker, out (string PositionBusinessId, DateTimeOffset AppliedAt, Guid Id) after)
    {
        after = default;
        if (Decode(marker) is not { } text || text.Split('.') is not ["a1", var position, var ticks, var id]
            || position.Length == 0
            || !long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out long t) || t < DateTimeOffset.MinValue.UtcTicks || t > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(id, "N", out Guid g))
        {
            return false;
        }

        var appliedAt = new DateTimeOffset(t, TimeSpan.Zero);
        if (ForApplication(position, appliedAt, g) != marker)
        {
            return false;
        }

        after = (position, appliedAt, g);
        return true;
    }

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value is > 0 and < 100_000;

    private static string Encode(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));

    private static string? Decode(string? marker)
    {
        if (string.IsNullOrEmpty(marker) || marker.Length > 200 || !Base64Url.IsValid(marker))
        {
            return null;
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(Base64Url.DecodeFromChars(marker));
        }
        catch (Exception e) when (e is FormatException or DecoderFallbackException or ArgumentException)
        {
            return null;
        }
    }
}
