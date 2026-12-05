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

    [Fact]
    public void AC3_normalizing_replaces_each_run_of_white_space_by_one_space_and_nothing_else()
    {
        PostingPassage.Normalize(" a \t\r\n b" + (char)0xA0 + (char)0x2028 + "c ").ShouldBe(" a b c ");
    }
}
