using System.Text;

namespace AnewHr.Domain.Engine;

/// <summary>
/// What a provider key may be (spec 0013, Clarify, The key; Requirement 3): 20 to 300 characters after trimming, each
/// of them printable ASCII (0x21–0x7E): no white space, no control character, and no letter outside ASCII, since a key
/// travels in an HTTP header, which cannot carry one (VERIFY round 1, Info-2; amendment A-10). No provider-specific
/// prefix is checked: formats change, and the connection test is the real check. A character is a code point (a
/// <see cref="Rune"/>), as the database counts them (docs/conventions.md, Known traps).
/// </summary>
public static class ProviderKeyRules
{
    public const int MinLength = 20;
    public const int MaxLength = 300;

    /// <summary>How many characters of the key the screen shows (and the database keeps readable).</summary>
    public const int ShownLength = 4;

    public static string Trim(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Trim();
    }

    public static int LengthOf(string key) => Trim(key).EnumerateRunes().Count();

    /// <summary>True when the trimmed key holds a character outside printable ASCII (0x21–0x7E).</summary>
    public static bool HoldsInvalidCharacter(string key) =>
        Trim(key).EnumerateRunes().Any(r => r.Value is < 0x21 or > 0x7E);

    public static bool IsAcceptable(string? key) =>
        key is not null && LengthOf(key) is >= MinLength and <= MaxLength && !HoldsInvalidCharacter(key);

    /// <summary>The last four characters of the trimmed key: all the product ever shows of it again.</summary>
    public static string LastFourOf(string key)
    {
        Rune[] runes = [.. Trim(key).EnumerateRunes()];
        return string.Concat(runes[^Math.Min(ShownLength, runes.Length)..].Select(r => r.ToString()));
    }
}
