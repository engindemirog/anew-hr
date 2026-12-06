using AnewHr.Application.Common.Localization;
using AnewHr.Application.Features.Localization;
using AnewHr.Domain.Localization;
using AnewHr.Infrastructure.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>
/// Spec 0021, AC-7 (BR-12b): the server's product texts follow the web app's fallback chain — the person's language,
/// then the organization's default, then English — for shipped and added languages alike, and never answer a raw key.
/// </summary>
public sealed class ProductTextsTests
{
    private readonly LocalizationTestBed _bed = new();

    private static readonly FixedBundle Bundle = new(
        new Dictionary<string, string> { ["export.title"] = "Export applications as CSV", ["export.cancel"] = "Cancel", ["export.done"] = "Exported" },
        new Dictionary<string, string> { ["export.title"] = "Başvuruları CSV olarak dışa aktar", ["export.cancel"] = "Vazgeç" });

    private ProductTexts Texts => new(Bundle, _bed.Store, _bed.Store);

    private void Translate(Language language, string key, string text) =>
        _bed.Store.Translations.Add(new Translation(Guid.CreateVersion7(), _bed.TenantId, language.Tag, key, text, LocalizationTestBed.Start));

    private void MakeDefault(Language language)
    {
        _bed.Store.Languages.ForEach(l => l.ClearDefault());
        language.MakeDefault();
    }

    [Fact]
    public async Task AC7_English_and_Turkish_come_from_the_shipped_files()
    {
        (await Texts.ForAsync(LanguageTag.English, _bed.Ct))("export.title").ShouldBe("Export applications as CSV");
        (await Texts.ForAsync(LanguageTag.Turkish, _bed.Ct))("export.title").ShouldBe("Başvuruları CSV olarak dışa aktar");
    }

    [Fact]
    public async Task AC7_a_text_missing_in_Turkish_falls_back_to_the_default_then_English()
    {
        (await Texts.ForAsync(LanguageTag.Turkish, _bed.Ct))("export.done").ShouldBe("Exported");
    }

    [Fact]
    public async Task AC7_an_added_language_partly_translated_falls_back_to_the_default_language_then_English()
    {
        Language german = _bed.Add("de");
        Language french = _bed.Add("fr", "Français");
        Translate(german, "export.title", "Bewerbungen als CSV exportieren");
        Translate(french, "export.title", "Exporter en CSV");
        Translate(french, "export.cancel", "Annuler");
        MakeDefault(french);

        Func<string, string> text = await Texts.ForAsync("de", _bed.Ct);

        text("export.title").ShouldBe("Bewerbungen als CSV exportieren", "its own translation");
        text("export.cancel").ShouldBe("Annuler", "the organization's default language");
        text("export.done").ShouldBe("Exported", "English where the default has none either");
    }

    [Fact]
    public async Task AC7_with_Turkish_as_the_default_an_added_language_falls_back_to_the_shipped_Turkish_texts()
    {
        Language german = _bed.Add("de");
        MakeDefault(_bed.Find(LanguageTag.Turkish));

        Func<string, string> text = await Texts.ForAsync(german.Tag, _bed.Ct);

        text("export.cancel").ShouldBe("Vazgeç");
        text("export.done").ShouldBe("Exported");
    }

    [Fact]
    public async Task AC7_a_key_without_an_English_text_throws_and_is_never_answered_as_itself()
    {
        Func<string, string> text = await Texts.ForAsync(LanguageTag.Turkish, _bed.Ct);

        Should.Throw<KeyNotFoundException>(() => text("export.nowhere"));
    }

    [Fact]
    public async Task AC7_an_empty_translation_counts_as_missing()
    {
        Language german = _bed.Add("de");
        Translate(german, "export.cancel", string.Empty);

        (await Texts.ForAsync(german.Tag, _bed.Ct))("export.cancel").ShouldBe("Cancel");
    }

    [Fact]
    public void The_embedded_bundle_holds_the_web_apps_English_and_Turkish_texts_and_no_other_language()
    {
        var bundle = new EmbeddedBundledTexts();

        bundle.For(LanguageTag.English).ShouldNotBeNull()["applicationStage.Screening"].ShouldBe("Screening");
        bundle.For(LanguageTag.Turkish).ShouldNotBeNull()["applicationStage.Screening"].ShouldBe("Ön değerlendirme");
        bundle.For(LanguageTag.English)!.Keys.ShouldBe(new EmbeddedTextCatalogue().English.Keys);
        bundle.For("de").ShouldBeNull();
    }

    private sealed class FixedBundle(IReadOnlyDictionary<string, string> english, IReadOnlyDictionary<string, string> turkish) : IBundledTexts
    {
        public IReadOnlyDictionary<string, string>? For(string tag) => tag switch
        {
            LanguageTag.English => english,
            LanguageTag.Turkish => turkish,
            _ => null,
        };
    }
}
