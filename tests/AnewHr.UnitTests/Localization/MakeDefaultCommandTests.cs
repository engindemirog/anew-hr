using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Localization.Commands.MakeDefault;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-6: any language can be the default; always exactly one.</summary>
public sealed class MakeDefaultCommandTests
{
    private readonly LocalizationTestBed _bed = new();

    private MakeDefaultCommandHandler Handler() => new(_bed.CurrentUser, _bed.Store, _bed.Store);

    [Fact]
    public async Task An_added_language_becomes_the_only_default_after_the_lock()
    {
        _bed.Add("de");

        await Handler().Handle(new MakeDefaultCommand("de"), _bed.Ct);

        _bed.Store.Languages.Where(l => l.IsDefault).Select(l => l.Tag).ShouldBe(["de"]);
        // The old default is cleared and saved first: the one-default index checks each row as it is written.
        _bed.Store.Steps.ShouldBe([$"lock organization {_bed.TenantId}", "save", "save"]);
    }

    [Fact]
    public async Task Making_the_default_the_default_changes_nothing()
    {
        await Handler().Handle(new MakeDefaultCommand("en"), _bed.Ct);

        _bed.Store.Languages.Where(l => l.IsDefault).Select(l => l.Tag).ShouldBe(["en"]);
    }

    [Fact]
    public async Task A_removed_or_unknown_language_is_not_found()
    {
        _bed.Add("de").Remove(LocalizationTestBed.Start);

        await Should.ThrowAsync<NotFoundException>(() => Handler().Handle(new MakeDefaultCommand("de"), _bed.Ct));
        await Should.ThrowAsync<NotFoundException>(() => Handler().Handle(new MakeDefaultCommand("fr"), _bed.Ct));
        _bed.Find("en").IsDefault.ShouldBeTrue();
    }
}
