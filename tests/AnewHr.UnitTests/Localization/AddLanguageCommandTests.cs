using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Localization.Commands.AddLanguage;
using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-2, AC-8: adding, the present-tag refusal, and restoring a removed tag.</summary>
public sealed class AddLanguageCommandTests
{
    private readonly LocalizationTestBed _bed = new();

    private AddLanguageCommandHandler Handler() => new(_bed.CurrentUser, _bed.Store, _bed.Store, _bed.Clock);

    [Fact]
    public async Task An_added_language_is_stored_normalized_and_offered()
    {
        AddLanguageResponse added = await Handler().Handle(new AddLanguageCommand("de-at", " Deutsch (Österreich) "), _bed.Ct);

        added.Tag.ShouldBe("de-AT");
        Language language = _bed.Find("de-AT");
        (language.Name, language.IsActive, language.IsDefault, language.IsBuiltIn, language.TenantId).ShouldBe(("Deutsch (Österreich)", true, false, false, _bed.TenantId));
        _bed.Store.Steps.ShouldBe([$"lock organization {_bed.TenantId}", "save"]);
    }

    [Theory]
    [InlineData("EN")]
    [InlineData("tr")]
    [InlineData("Tr")]
    public async Task A_present_tag_in_any_case_is_refused(string tag)
    {
        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => Handler().Handle(new AddLanguageCommand(tag, "Again"), _bed.Ct));

        refused.Code.ShouldBe(ConflictException.LanguageTagTaken);
        _bed.Store.Languages.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Adding_a_removed_tag_again_restores_the_row_and_its_translations()
    {
        Language german = _bed.Add("de");
        var saved = new Translation(Guid.CreateVersion7(), _bed.TenantId, "de", "shell.title", "ANEW Personal", LocalizationTestBed.Start);
        _bed.Store.Translations.Add(saved);
        german.Remove(LocalizationTestBed.Start);

        await Handler().Handle(new AddLanguageCommand("DE", "Deutsch"), _bed.Ct);

        _bed.Store.Languages.Count(l => l.Tag == "de").ShouldBe(1);
        german.IsActive.ShouldBeTrue();
        _bed.Store.Translations.ShouldBe([saved]);
    }
}
