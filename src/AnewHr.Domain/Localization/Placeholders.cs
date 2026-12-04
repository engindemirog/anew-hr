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

    public static IReadOnlyList<string> Of(string text) =>
        Placeholder().Matches(text).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToList();

    public static bool Match(string english, string translation) => Of(english).SequenceEqual(Of(translation), StringComparer.Ordinal);
}
