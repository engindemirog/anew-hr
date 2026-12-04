using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Localization.Commands.RemoveLanguage;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-6, AC-8: what may be removed, and the people who had chosen it.</summary>
public sealed class RemoveLanguageCommandTests
{
    private readonly LocalizationTestBed _bed = new();

    private RemoveLanguageCommandHandler Handler() => new(_bed.CurrentUser, _bed.Store, _bed.Store, _bed.Clock);

    [Fact]
    public async Task Removing_a_language_moves_its_people_to_the_default_after_the_lock_and_the_save()
    {
        Language german = _bed.Add("de");
        var gerd = new User(Guid.CreateVersion7(), _bed.TenantId, "Gerd", "gerd@acme.test", "hash", Role.Employee, LocalizationTestBed.Start);
        gerd.ChooseLanguage("de");
        _bed.Store.Users.Add(gerd);

        await Handler().Handle(new RemoveLanguageCommand("de"), _bed.Ct);

        german.IsActive.ShouldBeFalse();
        gerd.PreferredLanguage.ShouldBeNull();
        // Organization, language row, then users (docs/conventions.md, Known traps).
        _bed.Store.Steps.ShouldBe([$"lock organization {_bed.TenantId}", "save", "move users of de"]);
    }

    [Fact]
    public async Task English_is_refused()
    {
        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => Handler().Handle(new RemoveLanguageCommand("en"), _bed.Ct));

        refused.Code.ShouldBe(ConflictException.DefaultOrEnglish);
        _bed.Find("en").IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task The_default_is_refused_even_when_it_is_not_english()
    {
        _bed.Find("en").ClearDefault();
        _bed.Find("tr").MakeDefault();

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => Handler().Handle(new RemoveLanguageCommand("tr"), _bed.Ct));

        refused.Code.ShouldBe(ConflictException.DefaultOrEnglish);
        _bed.Find("tr").IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("not a tag")]
    public async Task An_unknown_language_is_not_found(string tag) =>
        await Should.ThrowAsync<NotFoundException>(() => Handler().Handle(new RemoveLanguageCommand(tag), _bed.Ct));

    [Fact]
    public async Task A_removed_language_is_not_found()
    {
        _bed.Add("de").Remove(LocalizationTestBed.Start);

        await Should.ThrowAsync<NotFoundException>(() => Handler().Handle(new RemoveLanguageCommand("de"), _bed.Ct));
    }

    [Fact]
    public async Task Turkish_can_be_removed_while_it_is_not_the_default()
    {
        await Handler().Handle(new RemoveLanguageCommand("TR"), _bed.Ct);

        _bed.Find("tr").IsActive.ShouldBeFalse();
    }
}
