using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Me.Commands.SetMyLanguage;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-7, plan A-1: a person's own language, held while it is saved.</summary>
public sealed class SetMyLanguageCommandTests
{
    private readonly LocalizationTestBed _bed = new();
    private readonly InMemoryIdentityStore _users = new();

    public SetMyLanguageCommandTests() => _users.Users.Add(_bed.Administrator);

    private SetMyLanguageCommandHandler Handler() => new(_bed.CurrentUser, _users, _bed.Store, _bed.Store);

    [Fact]
    public async Task An_offered_language_is_held_then_saved_as_the_persons_own()
    {
        _bed.Add("de");

        await Handler().Handle(new SetMyLanguageCommand("DE"), _bed.Ct);

        _bed.Administrator.PreferredLanguage.ShouldBe("de");
        _bed.Store.Steps.ShouldBe(["hold de", "save"]);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("not a tag")]
    public async Task A_language_not_offered_is_refused(string tag)
    {
        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => Handler().Handle(new SetMyLanguageCommand(tag), _bed.Ct));

        refused.Code.ShouldBe(ConflictException.LanguageNotFound);
        _bed.Administrator.PreferredLanguage.ShouldBeNull();
    }

    [Fact]
    public async Task A_removed_language_is_refused()
    {
        _bed.Add("de").Remove(LocalizationTestBed.Start);

        (await Should.ThrowAsync<ConflictException>(() => Handler().Handle(new SetMyLanguageCommand("de"), _bed.Ct))).Code.ShouldBe(ConflictException.LanguageNotFound);
    }
}
