using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Localization.Queries.GetLanguageOverview;
using AnewHr.Application.Features.Localization.Queries.GetTranslations;
using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-1, AC-2, AC-3: the Languages screen and the translation screen.</summary>
public sealed class LanguageQueryTests
{
    private readonly LocalizationTestBed _bed = new();

    private void Translate(string tag, string key, string text) =>
        _bed.Store.Translations.Add(new Translation(Guid.CreateVersion7(), _bed.TenantId, tag, key, text, LocalizationTestBed.Start));

    [Fact]
    public async Task The_overview_shows_each_language_with_its_translated_count_and_whether_it_can_be_removed()
    {
        _bed.Add("de");
        Translate("de", "shell.title", "ANEW Personal");
        Translate("de", "gone.key", "a key the product no longer has"); // not counted

        GetLanguageOverviewResponse overview = await new GetLanguageOverviewQueryHandler(_bed.Store, _bed.Store, _bed.Catalogue).Handle(new GetLanguageOverviewQuery(), _bed.Ct);

        overview.Total.ShouldBe(3);
        overview.Languages.Select(l => (l.Tag, l.Name, l.IsDefault, l.IsBuiltIn, l.Translated, l.CanBeRemoved)).ShouldBe(
        [
            ("en", "English", true, true, (int?)null, false),
            ("tr", "Türkçe", false, true, null, true),
            ("de", "Deutsch", false, false, 1, true),
        ]);
    }

    [Fact]
    public async Task The_translation_screen_lists_every_key_with_its_english_original_and_the_count()
    {
        _bed.Add("de");
        Translate("de", "status.version", "Fassung {{version}}");

        GetTranslationsResponse translations = await new GetTranslationsQueryHandler(_bed.Store, _bed.Store, _bed.Catalogue).Handle(new GetTranslationsQuery("de"), _bed.Ct);

        (translations.Tag, translations.Name, translations.Translated, translations.Total).ShouldBe(("de", "Deutsch", 1, 3));
        translations.Entries.Select(e => (e.Key, e.English, e.Text)).ShouldBe(
        [
            ("shell.title", "ANEW HR", (string?)null),
            ("status.version", "Version {{version}}", "Fassung {{version}}"),
            ("session.user", "{{name}} ({{role}})", null),
        ]);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    public async Task A_built_in_or_unknown_language_has_no_translation_screen(string tag) =>
        await Should.ThrowAsync<NotFoundException>(() =>
            new GetTranslationsQueryHandler(_bed.Store, _bed.Store, _bed.Catalogue).Handle(new GetTranslationsQuery(tag), _bed.Ct));
}

/// <summary>Spec 0006, AC-7, AC-8: the language a signed-in person sees.</summary>
public sealed class CurrentUserLanguageTests
{
    private readonly LocalizationTestBed _bed = new();
    private readonly AnewHr.UnitTests.Support.InMemoryIdentityStore _identity = new();

    private async Task<(string Language, bool Chosen)> LanguageAsync()
    {
        _identity.Users.Clear();
        _identity.Users.Add(_bed.Administrator);
        var handler = new AnewHr.Application.Features.Auth.Queries.GetCurrentUser.GetCurrentUserQueryHandler(_bed.CurrentUser, _identity, _identity, _bed.Store);
        var me = await handler.Handle(new AnewHr.Application.Features.Auth.Queries.GetCurrentUser.GetCurrentUserQuery(), _bed.Ct);
        return (me.Language, me.LanguageChosen);
    }

    [Fact]
    public async Task Without_a_choice_the_person_sees_the_organizations_default()
    {
        (await LanguageAsync()).ShouldBe(("en", false));
        _bed.Find("en").ClearDefault();
        _bed.Find("tr").MakeDefault();
        (await LanguageAsync()).ShouldBe(("tr", false)); // not their choice: a browser's stored choice may be adopted (F-7)
    }

    [Fact]
    public async Task The_persons_choice_wins_while_the_organization_offers_it()
    {
        Language german = _bed.Add("de");
        _bed.Administrator.ChooseLanguage("de");
        (await LanguageAsync()).ShouldBe(("de", true));

        german.Remove(LocalizationTestBed.Start);
        (await LanguageAsync()).ShouldBe(("en", false));
    }
}
