using System.Text.RegularExpressions;

namespace AnewHr.Domain.Localization;

/// <summary>
/// The <c>{{name}}</c> placeholders of a text (spec 0006, Requirement 3, AC-4). A translation must keep
/// exactly those of its English original, as a multiset: same names, same number of each, any order.
/// </summary>
public static partial class Placeholders
{
    [GeneratedRegex(@"\{\{\s*([^{}\s]+)\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    /// <summary>Exactly <c>{{name}}</c>: no spaces, no format, no <c>-</c>, no path, no extra brace around it.</summary>
    [GeneratedRegex(@"(?<!\{)\{\{[A-Za-z][A-Za-z0-9_]*\}\}(?!\})", RegexOptions.CultureInvariant)]
    private static partial Regex StrictPlaceholder();

    public static IReadOnlyList<string> Of(string text) =>
        Placeholder().Matches(text).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToList();

    public static bool Match(string english, string translation) => Of(english).SequenceEqual(Of(translation), StringComparer.Ordinal);

    /// <summary>
    /// True when the text is plain text with only exact <c>{{name}}</c> placeholders. Anything else i18next
    /// would interpret — <c>$t()</c> nesting, <c>{{x, format}}</c>, <c>{{- x}}</c> — is refused (review round 1, M-1).
    /// </summary>
    public static bool IsPlainText(string text)
    {
        string rest = StrictPlaceholder().Replace(text, string.Empty);
        return !rest.Contains("{{", StringComparison.Ordinal)
            && !rest.Contains("}}", StringComparison.Ordinal)
            && !rest.Contains("$t(", StringComparison.Ordinal);
    }
}
