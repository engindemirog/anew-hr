using System.Buffers.Text;
using AnewHr.Application.Common.Security;
using Shouldly;

namespace AnewHr.UnitTests.IntegrationKeys;

/// <summary>Spec 0023, AC-1 and AC-9: the key's shape, its 256 random bits, and that no text form prints it.</summary>
public sealed class IntegrationKeyTextTests
{
    [Fact]
    public void AC1_a_generated_key_is_the_marker_a_public_identifier_and_256_random_bits()
    {
        IntegrationKeyText key = IntegrationKeyText.Generate();
        string text = key.Reveal();

        text.Length.ShouldBe(61);
        text.ShouldStartWith("anhr_");
        text[17].ShouldBe('_');
        key.PublicId.Length.ShouldBe(12);
        key.PublicId.ShouldAllBe(c => IntegrationKeyText.PublicIdAlphabet.Contains(c));
        text.Substring(5, 12).ShouldBe(key.PublicId);
        key.Secret.Length.ShouldBe(32);
        Base64Url.DecodeFromChars(text.AsSpan(18)).ShouldBe(key.Secret.ToArray());
    }

    [Fact]
    public void AC1_keys_are_random_each_time()
    {
        IntegrationKeyText[] keys = [.. Enumerable.Range(0, 200).Select(_ => IntegrationKeyText.Generate())];

        keys.Select(k => k.PublicId).Distinct().Count().ShouldBe(200);
        keys.Select(k => Convert.ToHexString(k.Secret)).Distinct().Count().ShouldBe(200);
        // Every alphabet character turns up somewhere: the identifier uses all 32 symbols (5 bits each).
        string.Concat(keys.Select(k => k.PublicId)).Distinct().Count().ShouldBe(32);
    }

    [Fact]
    public void A_revealed_key_parses_back_to_the_same_identifier_and_secret()
    {
        IntegrationKeyText key = IntegrationKeyText.Generate();

        IntegrationKeyText.TryParse(key.Reveal(), out IntegrationKeyText? read).ShouldBeTrue();
        read!.PublicId.ShouldBe(key.PublicId);
        read.Secret.ToArray().ShouldBe(key.Secret.ToArray());
    }

    public static TheoryData<string> Malformed()
    {
        string good = IntegrationKeyText.Generate().Reveal();
        string secret = good[18..];
        return
        [
            string.Empty,
            "anhr_",
            good[..^1],
            good + "A",
            " " + good,
            good + " ",
            good + "\n",
            "ANHR_" + good[5..],
            "anhx_" + good[5..],
            "anhr-" + good[5..],
            good[..17] + "-" + secret,
            "anhr_" + good.Substring(5, 12).ToLowerInvariant() + good[17..],
            "anhr_" + "ABCDEFGHIJKI" + good[17..], // I is not in the alphabet
            "anhr_" + "ABCDEFGHIJKU" + good[17..], // nor U
            good[..18] + secret[..^1] + "=",
            good[..18] + "+" + secret[1..],
            good[..18] + "/" + secret[1..],
            good[..18] + secret[..^1] + "B", // a last character with low bits set is not canonical
            good[..18] + secret[..20] + " " + secret[21..],
            "Bearer " + good,
        ];
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void AC5_anything_not_shaped_exactly_like_an_issued_key_is_malformed(string text)
    {
        IntegrationKeyText.TryParse(text, out IntegrationKeyText? key).ShouldBeFalse(text);
        key.ShouldBeNull();
    }

    [Fact]
    public void AC5_no_text_is_malformed()
    {
        IntegrationKeyText.TryParse(null, out IntegrationKeyText? key).ShouldBeFalse();
        key.ShouldBeNull();
    }

    [Fact]
    public void AC9_no_text_form_of_a_key_prints_it()
    {
        IntegrationKeyText key = IntegrationKeyText.Generate();
        string text = key.Reveal();

        key.ToString().ShouldBe("[key]");
        $"{key}".ShouldNotContain(key.PublicId);
        new { Key = key }.ToString()!.ShouldNotContain(text[18..]);
    }

    /// <summary>
    /// Fix round 1 (review I-2): every example key in the integrator reference is one the product would accept — a
    /// canonical base64url secret (its last character carries two zero bits) — so an integrator copying its shape is
    /// never refused for the example's sake.
    /// </summary>
    [Fact]
    public void I2_every_example_key_in_the_integrator_reference_is_canonical()
    {
        string directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "AnewHr.slnx")))
        {
            directory = Path.GetDirectoryName(directory) ?? throw new InvalidOperationException("The repository root was not found.");
        }

        string reference = File.ReadAllText(Path.Combine(directory, "docs", "integration-api.md"));
        string[] examples = [.. System.Text.RegularExpressions.Regex.Matches(reference, "anhr_(?!whsec_)[A-Za-z0-9_-]{20,}").Select(m => m.Value)];

        examples.ShouldNotBeEmpty();
        examples.Where(example => !IntegrationKeyText.TryParse(example, out IntegrationKeyText? _)).ShouldBeEmpty("every example key parses");
    }
}
