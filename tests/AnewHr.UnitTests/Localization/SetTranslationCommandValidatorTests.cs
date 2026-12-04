using AnewHr.Application.Features.Localization.Commands.SetTranslation;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-4: length and placeholders, at the text.</summary>
public sealed class SetTranslationCommandValidatorTests
{
    private readonly LocalizationTestBed _bed = new();

    private ValidationResult Validate(string key, string text) =>
        new SetTranslationCommandValidator(_bed.Catalogue).Validate(new SetTranslationCommand("de", key, text));

    [Fact]
    public void A_text_of_a_thousand_characters_passes_and_of_a_thousand_and_one_is_refused()
    {
        Validate("shell.title", new string('x', 1000)).IsValid.ShouldBeTrue();
        Validate("shell.title", new string('x', 1001)).Errors.Select(e => (e.PropertyName, e.ErrorMessage)).ShouldBe([("Text", "validation.too-long")]);
    }

    [Theory]
    [InlineData("Version")]
    [InlineData("Version {{versio}}")]
    [InlineData("Version {{version}} {{version}}")]
    public void A_placeholder_mismatch_is_refused(string text) =>
        Validate("status.version", text).Errors.Select(e => (e.PropertyName, e.ErrorMessage)).ShouldBe([("Text", "validation.placeholders")]);

    [Theory]
    [InlineData("status.version", "Fassung {{version}}")]
    [InlineData("session.user", "{{role}}: {{name}}")]
    [InlineData("status.version", "")]
    [InlineData("unknown.key", "Anything {{at}} all")]
    public void Matching_placeholders_an_empty_text_or_an_unknown_key_pass(string key, string text) =>
        Validate(key, text).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("$t(shell.title)")]
    [InlineData("Fassung {{version, number}}")]
    [InlineData("Fassung {{- version}}")]
    [InlineData("Fassung {{ version }}")]
    public void Translation_syntax_is_refused_at_the_text(string text) =>
        Validate("status.version", text).Errors.Select(e => (e.PropertyName, e.ErrorMessage)).ShouldBe([("Text", "validation.translation-syntax")]);

    [Fact]
    public void Markup_is_only_text_and_passes() => Validate("shell.title", "<b>ANEW</b><script>alert(1)</script>").IsValid.ShouldBeTrue();
}
