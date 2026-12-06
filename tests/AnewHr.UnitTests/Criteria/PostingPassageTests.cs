using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Criteria;

/// <summary>
/// Spec 0014, AC-3: a passage is in the posting when it matches exactly — letter case counts — except that every run of
/// spaces and line breaks counts as one space on both sides.
/// </summary>
public sealed class PostingPassageTests
{
    private const string Posting = "We are hiring a Backend Developer.\r\n\r\nYou bring  five years of C#\nand PostgreSQL.\tEnglish is a plus.";

    [Theory]
    [InlineData("five years of C#")]
    [InlineData("five years of C# and PostgreSQL.")]
    [InlineData("five years of C#\r\nand PostgreSQL.")]
    [InlineData("Developer. You bring five years")]
    [InlineData("PostgreSQL. English is a plus.")]
    [InlineData("You  bring \n five")]
    public void AC3_a_passage_quoted_exactly_or_across_other_white_space_is_in_the_posting(string passage)
    {
        PostingPassage.IsIn(passage, Posting).ShouldBeTrue(passage);
    }

    [Theory]
    [InlineData("Five years of C#")]
    [InlineData("five years of c#")]
    [InlineData("five years of C #")]
    [InlineData("fiveyears of C#")]
    [InlineData("six years of C#")]
    [InlineData("five years of C#.")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n")]
    [InlineData(null)]
    public void AC3_a_passage_differing_in_case_letters_or_spacing_inside_a_word_or_empty_is_not_in_the_posting(string? passage)
    {
        PostingPassage.IsIn(passage, Posting).ShouldBeFalse(passage ?? "null");
    }

    [Fact]
    public void AC3_Turkish_letters_are_compared_exactly_not_by_culture()
    {
        const string posting = "İyi derecede İngilizce bilen, ISO 9001 sürecini yöneten bir muhasebe uzmanı arıyoruz.";

        PostingPassage.IsIn("İyi derecede İngilizce", posting).ShouldBeTrue();
        PostingPassage.IsIn("iyi derecede ingilizce", posting).ShouldBeFalse("case counts, also for the dotted capital İ");
        PostingPassage.IsIn("Iyi derecede Ingilizce", posting).ShouldBeFalse("I is not İ");
    }

    /// <summary>
    /// Review round 1, L-4 (spec revision 1 of AC-3): a posting pasted in decomposed form (NFD — "ş" as "s" and a
    /// combining cedilla, "İ" as "I" and a combining dot) and a passage the engine wrote composed (NFC) are the same
    /// text to the human, so both sides are compared in NFC. Case still counts.
    /// </summary>
    [Fact]
    public void AC3_L4_a_decomposed_Turkish_posting_and_a_composed_passage_are_compared_in_NFC()
    {
        const string composed = "İyi derecede İngilizce bilen, muhasebe süreçlerini yöneten bir uzman arıyoruz.";
        string decomposed = composed.Normalize(System.Text.NormalizationForm.FormD);
        decomposed.ShouldNotBe(composed, "the fixture really is decomposed");

        PostingPassage.IsIn("muhasebe süreçlerini yöneten", decomposed).ShouldBeTrue("composed passage, decomposed posting");
        PostingPassage.IsIn("muhasebe süreçlerini yöneten".Normalize(System.Text.NormalizationForm.FormD), composed).ShouldBeTrue("decomposed passage, composed posting");
        PostingPassage.IsIn("İyi derecede İngilizce", decomposed).ShouldBeTrue();
        PostingPassage.IsIn("iyi derecede ingilizce", decomposed).ShouldBeFalse("case still counts");
        PostingPassage.IsIn("Iyi derecede", decomposed).ShouldBeFalse("a base letter without its combining mark is another letter");
    }

    [Fact]
    public void AC3_L4_text_that_cannot_be_normalized_is_compared_as_it_is()
    {
        const string loneSurrogate = "C# \uD800 PostgreSQL";

        PostingPassage.IsIn("\uD800 PostgreSQL", loneSurrogate).ShouldBeTrue();
        PostingPassage.IsIn("C# PostgreSQL", loneSurrogate).ShouldBeFalse();
    }

    [Fact]
    public void AC3_normalizing_replaces_each_run_of_white_space_by_one_space_and_nothing_else()
    {
        PostingPassage.Normalize(" a \t\r\n b" + (char)0xA0 + (char)0x2028 + "c ").ShouldBe(" a b c ");
    }
}
