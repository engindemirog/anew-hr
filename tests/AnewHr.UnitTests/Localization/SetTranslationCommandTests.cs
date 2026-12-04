using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Localization.Commands.SetTranslation;
using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-3: saving, changing and clearing a translation; its language's version moves.</summary>
public sealed class SetTranslationCommandTests
{
    private readonly LocalizationTestBed _bed = new();

    private SetTranslationCommandHandler Handler() => new(_bed.CurrentUser, _bed.Store, _bed.Store, _bed.Catalogue, _bed.Store, _bed.Clock);

    [Fact]
    public async Task Saving_adds_then_changes_then_clearing_removes_the_translation()
    {
        Language german = _bed.Add("de");
        string before = german.Version;

        _bed.Clock.Advance(TimeSpan.FromSeconds(1));
        await Handler().Handle(new SetTranslationCommand("de", "shell.title", "  ANEW Personal  "), _bed.Ct);
        _bed.Store.Translations.ShouldHaveSingleItem().Text.ShouldBe("ANEW Personal");
        german.Version.ShouldNotBe(before);

        await Handler().Handle(new SetTranslationCommand("de", "shell.title", "ANEW HR auf Deutsch"), _bed.Ct);
        _bed.Store.Translations.ShouldHaveSingleItem().Text.ShouldBe("ANEW HR auf Deutsch");

        await Handler().Handle(new SetTranslationCommand("de", "shell.title", "   "), _bed.Ct);
        _bed.Store.Translations.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_key_is_not_found()
    {
        _bed.Add("de");

        await Should.ThrowAsync<NotFoundException>(() => Handler().Handle(new SetTranslationCommand("de", "no.such.key", "x"), _bed.Ct));
        _bed.Store.Translations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    [InlineData("fr")]
    public async Task A_built_in_or_unknown_language_is_not_found(string tag) =>
        await Should.ThrowAsync<NotFoundException>(() => Handler().Handle(new SetTranslationCommand(tag, "shell.title", "x"), _bed.Ct));

    [Fact]
    public async Task A_removed_language_is_not_found()
    {
        _bed.Add("de").Remove(LocalizationTestBed.Start);

        await Should.ThrowAsync<NotFoundException>(() => Handler().Handle(new SetTranslationCommand("de", "shell.title", "x"), _bed.Ct));
    }
}
