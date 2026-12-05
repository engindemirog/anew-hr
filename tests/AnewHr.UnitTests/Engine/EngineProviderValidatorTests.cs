using AnewHr.Application.Features.EngineProviders;
using AnewHr.Application.Features.EngineProviders.Commands.ChangeEngineModel;
using AnewHr.Application.Features.EngineProviders.Commands.ReplaceEngineKey;
using AnewHr.Application.Features.EngineProviders.Commands.SaveEngineProvider;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Engine;

/// <summary>Spec 0013, AC-2: saving or replacing is refused at the field, with a code and never the value.</summary>
public sealed class EngineProviderValidatorTests
{
    private static readonly string Twenty = "test-key-" + new string('a', 11);

    private static ValidationResult Save(string provider = "Anthropic", string model = "claude-opus-5-5", string? key = null) =>
        new SaveEngineProviderCommandValidator().Validate(new SaveEngineProviderCommand(provider, model, key ?? Twenty));

    private static ValidationResult Replace(string key) => new ReplaceEngineKeyCommandValidator().Validate(new ReplaceEngineKeyCommand(key, 1));

    public static TheoryData<string, string, string> RefusedKeys => new()
    {
        { "empty", "", "validation.required" },
        { "blank", "    ", "validation.required" },
        { "19 after trimming", "  " + Twenty[..19] + "  ", EngineProviderRules.KeyTooShort },
        { "301", "test-key-" + new string('b', 292), EngineProviderRules.KeyTooLong },
        { "space", "test-key-aaaa bbbbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },
        { "tab", "test-key-aaaa\tbbbbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },
        { "control", "test-key-aaaa\u0001bbbbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },

        // VERIFY Info-2 (amendment A-10): a key travels in an HTTP header, so only printable ASCII (0x21-0x7E) is accepted.
        { "Turkish letters", "test-key-şifreğüçbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },
        { "emoji", "test-key-aaaabbbbbbbb~\U0001F600\U0001F600", EngineProviderRules.KeyInvalidCharacters },
        { "no-break space", "test-key-aaaa bbbbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },
        { "Latin-1 letter", "test-key-aaaaébbbbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },
        { "DEL", "test-key-aaaa\u007Fbbbbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },
        { "full-width letter", "test-key-aaaaａbbbbbbbbbbb", EngineProviderRules.KeyInvalidCharacters },
    };

    [Fact]
    public void AC2_every_printable_ASCII_character_is_accepted_in_a_key()
    {
        string all = new([.. Enumerable.Range(0x21, 0x7E - 0x21 + 1).Select(c => (char)c)]);

        Save(key: all).IsValid.ShouldBeTrue();
        Replace(all).IsValid.ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(RefusedKeys))]
    public void AC2_a_refused_key_is_named_at_its_field_by_code_only(string kind, string key, string code)
    {
        _ = kind;
        foreach (ValidationResult result in new[] { Save(key: key), Replace(key) })
        {
            ValidationFailure failure = result.Errors.ShouldHaveSingleItem();
            (failure.PropertyName, failure.ErrorMessage).ShouldBe(("ApiKey", code));
            if (key.Trim().Length > 0)
            {
                failure.ErrorMessage.ShouldNotContain(key.Trim()[..9]);
                failure.AttemptedValue.ShouldBe(key);
            }
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(300)]
    public void AC2_keys_of_20_and_300_characters_are_accepted_and_surrounding_spaces_trimmed(int length)
    {
        string key = "test-key-" + new string('c', length - 9);

        Save(key: "  " + key + " ").IsValid.ShouldBeTrue();
        Replace(key).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("OpenAI", "claude-opus-5-5", "Provider", EngineProviderRules.ProviderUnknown)]
    [InlineData("anthropic", "claude-opus-5-5", "Provider", EngineProviderRules.ProviderUnknown)]
    [InlineData("0", "claude-opus-5-5", "Provider", EngineProviderRules.ProviderUnknown)]
    [InlineData("Anthropic", "claude-haiku-5-5", "Model", EngineProviderRules.ModelUnknown)]
    [InlineData("Anthropic", "", "Model", EngineProviderRules.ModelUnknown)]
    public void AC2_an_unknown_provider_or_model_is_refused_at_its_field(string provider, string model, string field, string code)
    {
        ValidationFailure failure = Save(provider, model).Errors.ShouldHaveSingleItem();
        (failure.PropertyName, failure.ErrorMessage).ShouldBe((field, code));
    }

    [Fact]
    public void AC2_changing_to_an_unknown_model_is_refused()
    {
        new ChangeEngineModelCommandValidator().Validate(new ChangeEngineModelCommand("gpt-5", 1)).Errors.ShouldHaveSingleItem().ErrorMessage.ShouldBe(EngineProviderRules.ModelUnknown);
        new ChangeEngineModelCommandValidator().Validate(new ChangeEngineModelCommand("claude-sonnet-5-5", 1)).IsValid.ShouldBeTrue();
    }
}
