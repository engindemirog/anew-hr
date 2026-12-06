using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;
using AnewHr.Application.Common.Localization;
using AnewHr.Domain.Localization;

namespace AnewHr.Infrastructure.Localization;

/// <summary>
/// The shipped English and Turkish texts, from <c>web/src/i18n/locales/en.json</c> and <c>tr.json</c> embedded into this
/// assembly at build time (spec 0021, plan step 2): the server writes the same texts the screens show, from one source.
/// </summary>
public sealed class EmbeddedBundledTexts : IBundledTexts
{
    public const string TurkishResourceName = "AnewHr.Localization.tr.json";

    private readonly IReadOnlyDictionary<string, string> _english = Read(EmbeddedTextCatalogue.ResourceName);

    private readonly IReadOnlyDictionary<string, string> _turkish = Read(TurkishResourceName);

    public IReadOnlyDictionary<string, string>? For(string tag) => tag switch
    {
        LanguageTag.English => _english,
        LanguageTag.Turkish => _turkish,
        _ => null,
    };

    private static ReadOnlyDictionary<string, string> Read(string resourceName)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"The embedded texts ({resourceName}) are missing.");
        using JsonDocument document = JsonDocument.Parse(stream);
        var texts = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        EmbeddedTextCatalogue.Flatten(document.RootElement, string.Empty, texts);
        return new ReadOnlyDictionary<string, string>(texts);
    }
}
