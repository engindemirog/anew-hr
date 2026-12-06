using System.Reflection;
using System.Text.Json;
using AnewHr.Application.Common.Localization;

namespace AnewHr.Infrastructure.Localization;

/// <summary>
/// Reads <c>web/src/i18n/locales/en.json</c>, embedded into this assembly at build time (plan 0006,
/// Risks): one source for the keys, so the catalogue cannot drift from the web app.
/// </summary>
public sealed class EmbeddedTextCatalogue : ITextCatalogue
{
    public const string ResourceName = "AnewHr.Localization.en.json";

    public EmbeddedTextCatalogue()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded English texts ({ResourceName}) are missing.");
        using JsonDocument document = JsonDocument.Parse(stream);
        var texts = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        Flatten(document.RootElement, string.Empty, texts);
        English = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(texts);
    }

    public IReadOnlyDictionary<string, string> English { get; }

    internal static void Flatten(JsonElement element, string prefix, OrderedDictionary<string, string> into)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string key = prefix.Length == 0 ? property.Name : $"{prefix}.{property.Name}";
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                Flatten(property.Value, key, into);
            }
            else
            {
                into.Add(key, property.Value.GetString() ?? string.Empty);
            }
        }
    }
}
