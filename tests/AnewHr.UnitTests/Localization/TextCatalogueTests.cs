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

    [Fact]
    public void S0015_the_cv_texts_are_in_the_catalogue_at_its_end_with_strict_placeholders_only()
    {
        string[] keys = [.. new EmbeddedTextCatalogue().English.Keys];
        string[] cv = [.. keys.Where(k => k.StartsWith("cv.", StringComparison.Ordinal) || k.StartsWith("errors.cvs.", StringComparison.Ordinal) || k.StartsWith("applicationEvidence.", StringComparison.Ordinal))];

        cv.Length.ShouldBe(66);
        // The spec's keys come after every earlier key; only later specs' keys follow them (spec 0018: kit, scorecard).
        string[] later = [.. keys.SkipWhile(k => k != cv[0]).Skip(cv.Length)];
        keys.SkipWhile(k => k != cv[0]).Take(cv.Length).ShouldBe(cv, "the spec's keys are one block after every earlier key");
        later.ShouldAllBe(k => k.StartsWith("kit.", StringComparison.Ordinal) || k.StartsWith("scorecard.", StringComparison.Ordinal));
        IReadOnlyDictionary<string, string> english = new EmbeddedTextCatalogue().English;
        foreach (string key in cv)
        {
            System.Text.RegularExpressions.Regex.Replace(english[key], @"{{[a-zA-Z]+}}", string.Empty).ShouldNotContain("{", customMessage: key);
        }
    }

    [Fact]
    public void S0018_the_kit_and_scorecard_texts_are_at_the_end_with_strict_placeholders_only()
    {
        string[] keys = [.. new EmbeddedTextCatalogue().English.Keys];
        string[] kit = [.. keys.Where(k => k.StartsWith("kit.", StringComparison.Ordinal) || k.StartsWith("scorecard.", StringComparison.Ordinal))];

        kit.ShouldNotBeEmpty();
        keys[^kit.Length..].ShouldBe(kit, "the spec's keys come last, after every earlier key");
        IReadOnlyDictionary<string, string> english = new EmbeddedTextCatalogue().English;
        foreach (string key in kit)
        {
            System.Text.RegularExpressions.Regex.Replace(english[key], @"{{[a-zA-Z]+}}", string.Empty).ShouldNotContain("{", customMessage: key);
        }
    }
}
