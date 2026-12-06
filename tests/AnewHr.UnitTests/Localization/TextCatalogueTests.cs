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
        keys[^cv.Length..].ShouldBe(cv, "the spec's keys come last, after every earlier key");
        IReadOnlyDictionary<string, string> english = new EmbeddedTextCatalogue().English;
        foreach (string key in cv)
        {
            System.Text.RegularExpressions.Regex.Replace(english[key], @"{{[a-zA-Z]+}}", string.Empty).ShouldNotContain("{", customMessage: key);
        }
    }

    [Fact]
    public void S0020_the_move_reason_texts_follow_the_interview_kit_before_the_cv_texts_with_strict_placeholders_only()
    {
        string[] keys = [.. new EmbeddedTextCatalogue().English.Keys];
        string[] groups = ["moveReason.", "moveDialog.", "moveSeveral.", "moveHistory."];
        string[] moves = [.. keys.Where(k => groups.Any(g => k.StartsWith(g, StringComparison.Ordinal)))];

        moves.Length.ShouldBe(39);
        int first = Array.IndexOf(keys, moves[0]);
        keys[first..(first + moves.Length)].ShouldBe(moves, "the spec's keys are listed together");
        // Spec 0019's summary group merged first and sits between spec 0018's scorecard group and these.
        keys[first - 1].ShouldStartWith("summary.");
        Array.FindLastIndex(keys, k => k.StartsWith("scorecard.", StringComparison.Ordinal)).ShouldBeLessThan(first);
        keys[first + moves.Length].ShouldStartWith("cv.");
        IReadOnlyDictionary<string, string> english = new EmbeddedTextCatalogue().English;
        foreach (string key in moves)
        {
            System.Text.RegularExpressions.Regex.Replace(english[key], @"{{[a-zA-Z]+}}", string.Empty).ShouldNotContain("{", customMessage: key);
        }
    }

    /// <summary>
    /// Spec 0021, AC-8 (plan 0021, A-4): the export texts are one group between spec 0017's comparison group and spec
    /// 0018's kit group — the end of the catalogue is pinned by S0015 and S0020 — with strict placeholders only; the
    /// file's own texts (headings, Active, Archived) are among them, and the server's bundled Turkish holds every one.
    /// </summary>
    [Fact]
    public void S0021_the_export_texts_follow_the_comparison_before_the_kit_with_strict_placeholders_only()
    {
        string[] keys = [.. new EmbeddedTextCatalogue().English.Keys];
        string[] export = [.. keys.Where(k => k.StartsWith("export.", StringComparison.Ordinal))];

        export.Length.ShouldBe(27);
        int first = Array.IndexOf(keys, export[0]);
        keys[first..(first + export.Length)].ShouldBe(export, "the spec's keys are listed together");
        keys[first - 1].ShouldStartWith("comparison.");
        keys[first + export.Length].ShouldStartWith("kit.");
        IReadOnlyDictionary<string, string> english = new EmbeddedTextCatalogue().English;
        IReadOnlyDictionary<string, string> turkish = new AnewHr.Infrastructure.Localization.EmbeddedBundledTexts().For("tr")!;
        foreach (string key in export)
        {
            System.Text.RegularExpressions.Regex.Replace(english[key], @"{{[a-zA-Z]+}}", string.Empty).ShouldNotContain("{", customMessage: key);
            turkish[key].ShouldNotBeNullOrWhiteSpace(key);
        }

        foreach (string key in AnewHr.Application.Features.Pipeline.PipelineCsv.HeadingKeys.Append(AnewHr.Application.Features.Pipeline.PipelineCsv.ActiveKey).Append(AnewHr.Application.Features.Pipeline.PipelineCsv.ArchivedKey))
        {
            export.ShouldContain(key);
        }
    }
}
