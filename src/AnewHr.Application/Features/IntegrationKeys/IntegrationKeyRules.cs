using AnewHr.Domain.Identity;

namespace AnewHr.Application.Features.IntegrationKeys;

/// <summary>The create dialog's field rules and their codes (spec 0023, Clarify, What a key is; AC-1).</summary>
public static class IntegrationKeyRules
{
    public const string NameLineBreak = "integration-keys.name-line-break";
    public const string PermissionRequired = "integration-keys.permission-required";
    public const string PermissionUnknown = "integration-keys.permission-unknown";
    public const string ExpiryUnknown = "integration-keys.expiry-unknown";

    /// <summary>The name as stored: trimmed.</summary>
    public static string NameOf(string? name) => (name ?? string.Empty).Trim();

    /// <summary>Counted in code points, as the database's <c>char_length</c> (Known traps, spec 0011).</summary>
    public static bool NameFits(string? name) => NameOf(name).EnumerateRunes().Count() <= IntegrationKey.NameMaxLength;

    /// <summary>No line break or other control or separator character that breaks a line.</summary>
    public static bool NameIsOneLine(string? name) =>
        !NameOf(name).Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator);

    /// <summary>Exactly a listed permission name, case and all.</summary>
    public static bool TryParsePermission(string? value, out IntegrationPermission permission)
    {
        permission = default;
        foreach (IntegrationPermission candidate in Enum.GetValues<IntegrationPermission>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.Ordinal))
            {
                permission = candidate;
                return true;
            }
        }

        return false;
    }
}
