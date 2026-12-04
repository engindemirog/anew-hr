using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-2: the tag grammar, its normal case, and the right-to-left refusal.</summary>
public sealed class LanguageTagTests
{
    [Theory]
    [InlineData("de", "de")]
    [InlineData("DE", "de")]
    [InlineData("de-at", "de-AT")]
    [InlineData("de-AT", "de-AT")]
    [InlineData("pt-br", "pt-BR")]
    [InlineData("zh-hant-tw", "zh-Hant-TW")]
    [InlineData("es-419", "es-419")]
    [InlineData("fil", "fil")]
    [InlineData(" fr ", "fr")]
    public void A_valid_tag_is_stored_in_its_normal_case(string given, string stored)
    {
        LanguageTag.TryNormalize(given, out string normalized).ShouldBeTrue();
        normalized.ShouldBe(stored);
    }

    [Theory]
    [InlineData("d")]
    [InlineData("deutsch")]
    [InlineData("de_DE")]
    [InlineData("x-private")]
    [InlineData("de-")]
    [InlineData("-de")]
    [InlineData("de-AT-extra")]
    [InlineData("d3")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void An_invalid_tag_is_refused(string? given) =>
        LanguageTag.TryNormalize(given, out _).ShouldBeFalse();

    [Theory]
    [InlineData("ar")]
    [InlineData("he")]
    [InlineData("fa")]
    [InlineData("ur")]
    [InlineData("ar-EG")]
    [InlineData("HE")]
    [InlineData("az-Arab")]
    public void A_right_to_left_tag_is_recognised(string given)
    {
        LanguageTag.TryNormalize(given, out string normalized).ShouldBeTrue();
        LanguageTag.IsRightToLeft(normalized).ShouldBeTrue();
    }

    [Theory]
    [InlineData("de")]
    [InlineData("tr")]
    [InlineData("az-Latn")]
    public void A_left_to_right_tag_is_not_right_to_left(string tag) =>
        LanguageTag.IsRightToLeft(tag).ShouldBeFalse();
}
