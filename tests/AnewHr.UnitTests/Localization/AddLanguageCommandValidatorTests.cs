using AnewHr.Application.Features.Localization.Commands.AddLanguage;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-2: each refusal at its own field.</summary>
public sealed class AddLanguageCommandValidatorTests
{
    private static ValidationResult Validate(string tag, string name) => new AddLanguageCommandValidator().Validate(new AddLanguageCommand(tag, name));

    private static IEnumerable<(string Field, string Code)> Errors(ValidationResult result) =>
        result.Errors.Select(e => (e.PropertyName, e.ErrorMessage));

    [Theory]
    [InlineData("de")]
    [InlineData("de-at")]
    [InlineData("pt-BR")]
    public void A_valid_tag_and_name_pass(string tag) => Validate(tag, "Deutsch").IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("d")]
    [InlineData("deutsch")]
    [InlineData("de_DE")]
    [InlineData("x-private")]
    public void An_invalid_tag_is_refused_at_the_tag(string tag) =>
        Errors(Validate(tag, "Deutsch")).ShouldBe([("Tag", "validation.language-tag")]);

    [Theory]
    [InlineData("ar")]
    [InlineData("he")]
    public void A_right_to_left_tag_is_refused_at_the_tag(string tag) =>
        Errors(Validate(tag, "Name")).ShouldBe([("Tag", "validation.language-rtl")]);

    [Fact]
    public void An_empty_tag_is_required() => Errors(Validate(" ", "Deutsch")).ShouldBe([("Tag", "validation.required")]);

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("   ", "validation.required")]
    public void An_empty_name_is_refused_at_the_name(string name, string code) => Errors(Validate("de", name)).ShouldBe([("Name", code)]);

    [Fact]
    public void A_name_of_fifty_characters_passes_and_of_fifty_one_is_refused()
    {
        Validate("de", new string('x', 50)).IsValid.ShouldBeTrue();
        Errors(Validate("de", new string('x', 51))).ShouldBe([("Name", "validation.too-long")]);
    }
}
