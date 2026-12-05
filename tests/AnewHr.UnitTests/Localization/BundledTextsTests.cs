using System.Runtime.CompilerServices;
using System.Text.Json;
using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>
/// Spec 0009, AC-9 (plan 0009, step 5): the product's own texts follow the strict grammar admin-entered
/// translations must follow (spec 0006, M-1). Every English text is plain text with only exact
/// <c>{{name}}</c> placeholders, and every Turkish text keeps the placeholders of its English original.
/// </summary>
public sealed class BundledTextsTests
{
    private static string LocaleFile(string language, [CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "web", "src", "i18n", "locales", $"{language}.json"));

    private static Dictionary<string, string> Texts(string language)
    {
        var texts = new Dictionary<string, string>();
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(LocaleFile(language)));
        Flatten(document.RootElement, string.Empty, texts);
        return texts;
    }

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

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void Every_bundled_text_is_plain_text_with_only_exact_placeholders(string language)
    {
        Dictionary<string, string> texts = Texts(language);

        texts.ShouldNotBeEmpty();
        texts.Where(t => !Placeholders.IsPlainText(t.Value)).Select(t => t.Key).ShouldBeEmpty();
    }

    [Fact]
    public void Every_turkish_text_keeps_the_placeholders_of_its_english_original()
    {
        Dictionary<string, string> english = Texts("en");
        Dictionary<string, string> turkish = Texts("tr");

        turkish.Keys.Order(StringComparer.Ordinal).ShouldBe(english.Keys.Order(StringComparer.Ordinal));
        english.Where(e => !Placeholders.Match(e.Value, turkish[e.Key])).Select(e => e.Key).ShouldBeEmpty();
    }

    [Fact]
    public void The_check_refuses_what_i18next_would_interpret()
    {
        // The test's own guard: the grammar it applies is the strict one.
        Placeholders.IsPlainText("{{businessId}} is open.").ShouldBeTrue();
        Placeholders.IsPlainText("{{count, number}} criteria").ShouldBeFalse();
        Placeholders.IsPlainText("{{- name}}").ShouldBeFalse();
        Placeholders.IsPlainText("$t(other.key)").ShouldBeFalse();
    }
}
