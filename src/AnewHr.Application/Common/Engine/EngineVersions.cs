using System.Text.RegularExpressions;

namespace AnewHr.Application.Common.Engine;

/// <summary>
/// The engine version stamped on every engine call (spec 0013, Clarify, Audit): the product version, a slash, the
/// version of the task's instructions. Characters outside the allowed set are replaced, so it always has the shape the
/// audit log checks (<c>AuditEngineDetail.EngineVersionShape</c>).
/// </summary>
public static partial class EngineVersions
{
    public static string Of(string productVersion, string instructionsVersion)
    {
        string product = NotVersionCharacters().Replace(productVersion ?? string.Empty, "-");
        product = product.Length > 96 ? product[..96] : product.Length == 0 ? "0" : product;
        return $"{product}/{instructionsVersion}";
    }

    [GeneratedRegex("[^0-9A-Za-z.+_-]", RegexOptions.CultureInvariant)]
    private static partial Regex NotVersionCharacters();
}
