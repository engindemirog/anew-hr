using System.Text.RegularExpressions;

namespace AnewHr.Domain.Localization;

/// <summary>
/// A language tag as the organization stores it (spec 0006, Requirement 2): a 2–3 letter language,
/// an optional 4-letter script and an optional region (2 letters or 3 digits), each in its normal case
/// (<c>de-at</c> → <c>de-AT</c>, <c>zh-hant-tw</c> → <c>zh-Hant-TW</c>). Private-use and extended tags are
/// refused. Right-to-left languages are recognised so they can be refused (out of scope, B-31).
/// </summary>
public static partial class LanguageTag
{
    public const int MaxLength = 16;
    public const string English = "en";
    public const string Turkish = "tr";

    private static readonly HashSet<string> RightToLeftLanguages = new(StringComparer.Ordinal)
    {
        "ar", "arc", "ckb", "dv", "fa", "he", "iw", "ks", "ku", "ps", "sd", "syr", "ug", "ur", "yi",
    };

    private static readonly HashSet<string> RightToLeftScripts = new(StringComparer.Ordinal)
    {
        "Adlm", "Arab", "Hebr", "Nkoo", "Rohg", "Syrc", "Thaa",
    };

    [GeneratedRegex("^(?<language>[A-Za-z]{2,3})(-(?<script>[A-Za-z]{4}))?(-(?<region>[A-Za-z]{2}|[0-9]{3}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex Grammar();

    /// <summary>The tag in its normal case, or false when it is not a tag of this grammar.</summary>
    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;
        Match match = Grammar().Match(value?.Trim() ?? string.Empty);
        if (!match.Success)
        {
            return false;
        }

        string language = match.Groups["language"].Value.ToLowerInvariant();
        string script = match.Groups["script"].Success
            ? char.ToUpperInvariant(match.Groups["script"].Value[0]) + match.Groups["script"].Value[1..].ToLowerInvariant()
            : string.Empty;
        string region = match.Groups["region"].Value.ToUpperInvariant();
        normalized = string.Join('-', new[] { language, script, region }.Where(part => part.Length > 0));
        return true;
    }

    /// <summary>Whether a normalized tag is written right to left (its language, or its script).</summary>
    public static bool IsRightToLeft(string normalizedTag)
    {
        string[] parts = normalizedTag.Split('-');
        return RightToLeftLanguages.Contains(parts[0].ToLowerInvariant())
            || parts.Skip(1).Any(part => part.Length == 4 && RightToLeftScripts.Contains(char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
    }
}
