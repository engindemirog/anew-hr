using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, BR-12c/d, AC-6, AC-8: the rules of a language row.</summary>
public sealed class LanguageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Fact]
    public void An_organization_starts_with_english_as_default_and_turkish()
    {
        IReadOnlyList<Language> builtIn = Language.BuiltIns(Tenant, Now);

        builtIn.Select(l => (l.Tag, l.Name, l.IsDefault, l.IsBuiltIn)).ShouldBe([("en", "English", true, true), ("tr", "Türkçe", false, true)]);
        builtIn.ShouldAllBe(l => l.TenantId == Tenant && l.IsActive);
    }

    [Fact]
    public void An_added_language_is_neither_built_in_nor_default()
    {
        var german = Language.Add(Guid.CreateVersion7(), Tenant, "de", " Deutsch ", Now);

        (german.Tag, german.Name, german.IsBuiltIn, german.IsDefault, german.IsActive).ShouldBe(("de", "Deutsch", false, false, true));
    }

    [Fact]
    public void English_and_the_default_cannot_be_removed()
    {
        IReadOnlyList<Language> builtIn = Language.BuiltIns(Tenant, Now);
        Language english = builtIn[0];
        Language turkish = builtIn[1];
        english.ClearDefault();
        turkish.MakeDefault();

        english.CanBeRemoved.ShouldBeFalse();
        turkish.CanBeRemoved.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => english.Remove(Now));
        Should.Throw<InvalidOperationException>(() => turkish.Remove(Now));
    }

    [Fact]
    public void A_removed_language_is_restored_with_its_new_name_and_cannot_be_made_default_while_removed()
    {
        var german = Language.Add(Guid.CreateVersion7(), Tenant, "de", "Deutsch", Now);
        german.CanBeRemoved.ShouldBeTrue();

        german.Remove(Now);
        german.IsActive.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(german.MakeDefault);

        german.Restore("Deutsch (DE)", Now.AddMinutes(1));
        (german.IsActive, german.Name, german.UpdatedAt).ShouldBe((true, "Deutsch (DE)", Now.AddMinutes(1)));
    }

    [Fact]
    public void A_translation_change_moves_the_languages_version()
    {
        var german = Language.Add(Guid.CreateVersion7(), Tenant, "de", "Deutsch", Now);
        string before = german.Version;

        german.Touch(Now.AddSeconds(1));

        german.Version.ShouldNotBe(before);
    }

    [Fact]
    public void A_person_has_no_language_of_their_own_until_they_choose_one()
    {
        var user = new User(Guid.CreateVersion7(), Tenant, "Ada", "ada@acme.test", "hash", Role.Admin, Now);
        user.PreferredLanguage.ShouldBeNull();

        user.ChooseLanguage("de");

        user.PreferredLanguage.ShouldBe("de");
    }
}
