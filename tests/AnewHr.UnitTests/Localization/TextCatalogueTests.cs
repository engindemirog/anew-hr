using System.Runtime.CompilerServices;
using System.Text.Json;
using AnewHr.Infrastructure.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>
/// Spec 0006, plan step 2: the product's keys and English texts come from the web app's own
/// <c>en.json</c>, embedded at build time, so the translation screen and the web app never drift.
/// </summary>
public sealed class TextCatalogueTests
{
    private static string WebEnglishFile([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "web", "src", "i18n", "locales", "en.json"));

    private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> into)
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
                into[key] = property.Value.GetString()!;
            }
        }
    }

    [Fact]
    public void The_catalogue_holds_every_key_and_english_text_of_the_web_app_and_nothing_else()
    {
        var web = new Dictionary<string, string>();
        using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(WebEnglishFile())))
        {
            Flatten(document.RootElement, string.Empty, web);
        }

        IReadOnlyDictionary<string, string> catalogue = new EmbeddedTextCatalogue().English;

        catalogue.Count.ShouldBe(web.Count);
        catalogue.OrderBy(e => e.Key, StringComparer.Ordinal).ShouldBe(web.OrderBy(e => e.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void Keys_are_listed_in_the_order_of_the_file()
    {
        var catalogue = new EmbeddedTextCatalogue();

        catalogue.English.Keys.First().ShouldBe("shell.title");
        catalogue.English["status.version"].ShouldBe("Version {{version}}");
    }
}
