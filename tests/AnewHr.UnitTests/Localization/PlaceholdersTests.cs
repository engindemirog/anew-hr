using AnewHr.Domain.Localization;
using Shouldly;

namespace AnewHr.UnitTests.Localization;

/// <summary>Spec 0006, AC-4: a translation keeps exactly the placeholders of its English original.</summary>
public sealed class PlaceholdersTests
{
    [Theory]
    [InlineData("Version {{version}}", "Sürüm {{version}}")]
    [InlineData("{{name}} ({{role}})", "{{role}}: {{name}}")]
    [InlineData("{{name}} ({{role}})", "{{ role }}: {{ name }}")]
    [InlineData("All systems running", "Alles läuft")]
    [InlineData("{{count}} of {{count}}", "{{count}} / {{count}}")]
    public void The_same_placeholders_in_any_order_match(string english, string translation) =>
        Placeholders.Match(english, translation).ShouldBeTrue();

    [Theory]
    [InlineData("Version {{version}}", "Version")]
    [InlineData("Version {{version}}", "Version {{versio}}")]
    [InlineData("Version {{version}}", "Version {{version}} {{version}}")]
    [InlineData("All systems running", "Alles {{läuft}}")]
    [InlineData("{{name}} ({{role}})", "{{name}}")]
    public void A_missing_extra_or_renamed_placeholder_does_not_match(string english, string translation) =>
        Placeholders.Match(english, translation).ShouldBeFalse();

    [Fact]
    public void The_names_are_listed_sorted_with_repeats() =>
        Placeholders.Of("{{b}} {{ a }} {{b}}").ShouldBe(["a", "b", "b"]);
}

/// <summary>Spec 0006, review round 1 (M-1): only plain text and exact <c>{{name}}</c> placeholders, nothing i18next would interpret.</summary>
public sealed class TranslationSyntaxTests
{
    [Theory]
    [InlineData("Alles läuft")]
    [InlineData("Fassung {{version}}")]
    [InlineData("{{name}} ({{role}})")]
    [InlineData("Preis: 5 $ (t) {x} }{")]
    public void Plain_text_and_exact_placeholders_pass(string text) => Placeholders.IsPlainText(text).ShouldBeTrue();

    [Theory]
    [InlineData("$t(shell.title)")]
    [InlineData("Siehe $t(shell.tagline) hier")]
    [InlineData("{{version, number}}")]
    [InlineData("{{- version}}")]
    [InlineData("{{ version }}")]
    [InlineData("{{version")]
    [InlineData("version}}")]
    [InlineData("{{}}")]
    [InlineData("{{a.b}}")]
    [InlineData("{{{version}}}")]
    public void Anything_i18next_would_interpret_is_refused(string text) => Placeholders.IsPlainText(text).ShouldBeFalse();
}
