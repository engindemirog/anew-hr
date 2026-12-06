using AnewHr.Application.Common.Documents;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>
/// Spec 0016, AC-2 (Clarify, Evidence for every verdict): a passage stands only when it is 10–500 characters, found in one
/// page of the masked CV text (NFC, white space runs as one space, letter case counts), and among the first three accepted
/// of its row; anything else is dropped and counted. The source page is the product's, never the engine's.
/// </summary>
public sealed class PassageMatcherTests
{
    private static readonly CvSection Page1 = new(1, "[NAME]\nSenior backend developer\n\nSix years of C# and .NET  in production.\nLed a team of four engineers.");
    private static readonly CvSection Page2 = new(2, "Basic Docker knowledge.\nEnglish: fluent (C1).\nİstanbul Teknik Üniversitesi, Bilgisayar Mühendisliği");

    private static PassageCheck Check(params string[] passages) => PassageMatcher.Check(passages, PassageMatcher.Index([Page1, Page2]), pagesNumbered: true);

    [Fact]
    public void AC2_a_passage_exactly_in_a_page_is_accepted_with_that_page()
    {
        PassageCheck check = Check("Basic Docker knowledge.");

        check.Accepted.ShouldBe([new AcceptedPassage("Basic Docker knowledge.", 2)]);
        check.Dropped.ShouldBe(0);
    }

    [Theory]
    [InlineData("Six years of C# and .NET in production.", "Six years of C# and .NET  in production.")]
    [InlineData("Six years of C# and\n.NET in production.", "Six years of C# and .NET  in production.")]
    [InlineData("  Led a team of four engineers.\r\n", "Led a team of four engineers.")]
    [InlineData("developer Six years of C#", "developer\n\nSix years of C#")]
    public void AC2_a_passage_differing_only_in_spaces_and_line_breaks_is_accepted_as_it_stands_in_the_CV(string passage, string asInCv)
    {
        Check(passage).Accepted.ShouldBe([new AcceptedPassage(asInCv, 1)]);
    }

    [Fact]
    public void AC2_a_passage_in_decomposed_form_matches_the_composed_CV_text()
    {
        string decomposed = "Bilgisayar Mühendisliği".Normalize(System.Text.NormalizationForm.FormD);

        Check(decomposed).Accepted.ShouldHaveSingleItem().Text.ShouldBe("Bilgisayar Mühendisliği");
    }

    [Theory]
    [InlineData("Six years of C# and .NET in production!")] // one character changed
    [InlineData("six years of C# and .NET in production.")] // letter case
    [InlineData("Seven years of C# and .NET")] // invented
    [InlineData("engineers. Basic Docker knowledge.")] // spans two pages
    [InlineData("Sixyears of C# and .NET")] // spacing inside a word
    public void AC2_a_passage_not_in_one_page_of_the_masked_text_is_dropped(string passage)
    {
        PassageCheck check = Check(passage);

        check.Accepted.ShouldBeEmpty();
        check.Dropped.ShouldBe(1);
    }

    [Fact]
    public void AC2_lengths_9_and_501_are_dropped_and_10_and_500_are_accepted()
    {
        string longPage = string.Concat(Enumerable.Repeat("abcdefghij", 60));
        CvSection[] pages = [new(1, longPage)];

        PassageCheck check = PassageMatcher.Check([longPage[..9], longPage[..10], longPage[..500], longPage[..501]], PassageMatcher.Index(pages), pagesNumbered: true);

        check.Accepted.Select(a => a.Text.Length).ShouldBe([10, 500]);
        check.Dropped.ShouldBe(2);
    }

    [Theory]
    [InlineData("    .NET    ")] // 12 characters raw, 4 once trimmed
    [InlineData("a         ")] // 10 characters raw, 1 once trimmed
    [InlineData("C#\n\n\n\n\n\n\nand")] // 12 characters raw, 6 once collapsed
    public void AC2_the_length_bound_applies_to_the_collapsed_trimmed_passage_not_the_raw_answer(string passage)
    {
        PassageCheck check = Check(passage);

        check.Accepted.ShouldBeEmpty();
        check.Dropped.ShouldBe(1);
    }

    [Fact]
    public void AC2_a_10_and_a_500_character_passage_with_padding_are_accepted()
    {
        string longPage = string.Concat(Enumerable.Repeat("abcdefghij", 60));
        CvSection[] pages = [new(1, longPage)];

        PassageCheck check = PassageMatcher.Check(["   " + longPage[..10] + "\n\n", "\n  " + longPage[..500] + "   "], PassageMatcher.Index(pages), pagesNumbered: true);

        check.Accepted.Select(a => a.Text.Length).ShouldBe([10, 500]);
        check.Dropped.ShouldBe(0);
    }

    [Fact]
    public void AC2_the_shown_passage_is_the_CV_s_own_text_for_the_bounded_passage_and_differs_from_it_only_in_white_space()
    {
        string tenWords = "alpha beta gamma delta epsilon zeta eta theta iota kappa";
        string asInCv = tenWords.Replace(" ", "\n\n\n", StringComparison.Ordinal);

        AcceptedPassage shown = PassageMatcher.Check([tenWords], PassageMatcher.Index([new CvSection(1, "x " + asInCv + " y")]), pagesNumbered: true)
            .Accepted.ShouldHaveSingleItem();

        shown.Text.ShouldBe(asInCv);
        shown.Text.Where(c => !char.IsWhiteSpace(c)).ShouldBe(tenWords.Where(c => !char.IsWhiteSpace(c)));
    }

    [Fact]
    public void AC2_lengths_count_code_points_not_UTF16_units()
    {
        string tenEmoji = string.Concat(Enumerable.Repeat("😀", 10)); // 10 code points, 20 UTF-16 units
        string page = "x " + tenEmoji + string.Concat(Enumerable.Repeat("😀", 491)) + " y";
        string fiveHundredOne = string.Concat(Enumerable.Repeat("😀", 501));

        PassageCheck check = PassageMatcher.Check([tenEmoji, fiveHundredOne], PassageMatcher.Index([new CvSection(1, page)]), pagesNumbered: true);

        check.Accepted.ShouldHaveSingleItem().Text.ShouldBe(tenEmoji);
        check.Dropped.ShouldBe(1);
    }

    [Fact]
    public void AC2_the_fourth_accepted_passage_of_a_row_is_dropped_and_the_first_three_kept_in_the_engine_s_order()
    {
        PassageCheck check = Check(
            "Led a team of four engineers.",
            "Invented passage, not in the CV.",
            "Basic Docker knowledge.",
            "Senior backend developer",
            "English: fluent (C1).");

        check.Accepted.Select(a => a.Text).ShouldBe(["Led a team of four engineers.", "Basic Docker knowledge.", "Senior backend developer"]);
        check.Dropped.ShouldBe(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("          ")]
    [InlineData("\n\n\n\n\n\n\n\n\n\n\n")]
    public void AC2_an_empty_or_blank_passage_is_dropped(string passage)
    {
        Check(passage).Dropped.ShouldBe(1);
    }

    [Fact]
    public void AC2_a_DOCX_passage_has_no_page()
    {
        PassageMatcher.Check(["Basic Docker knowledge."], PassageMatcher.Index([new CvSection(1, "Basic Docker knowledge.")]), pagesNumbered: false)
            .Accepted.ShouldBe([new AcceptedPassage("Basic Docker knowledge.", null)]);
    }

    [Theory]
    [InlineData(MatchVerdict.Met, 0, MatchVerdict.Uncertain)]
    [InlineData(MatchVerdict.NotMet, 0, MatchVerdict.Uncertain)]
    [InlineData(MatchVerdict.Uncertain, 0, MatchVerdict.Uncertain)]
    [InlineData(MatchVerdict.Met, 1, MatchVerdict.Met)]
    [InlineData(MatchVerdict.NotMet, 3, MatchVerdict.NotMet)]
    [InlineData(MatchVerdict.Uncertain, 2, MatchVerdict.Uncertain)]
    public void AC2_BR02_met_and_not_met_without_an_accepted_passage_are_shown_uncertain(MatchVerdict engine, int accepted, MatchVerdict shown)
    {
        MatchAssessmentRow.ShownVerdictOf(engine, accepted).ShouldBe(shown);
    }

    /// <summary>Counts every read of the pages: an enumeration or an index lookup.</summary>
    private sealed class CountingPages(params CvSection[] pages) : IReadOnlyList<CvSection>
    {
        public int Reads { get; private set; }

        public int Count => pages.Length;

        public CvSection this[int index]
        {
            get
            {
                Reads++;
                return pages[index];
            }
        }

        public IEnumerator<CvSection> GetEnumerator()
        {
            Reads++;
            return ((IEnumerable<CvSection>)pages).GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void L3_the_pages_are_indexed_once_and_the_index_serves_every_row_s_check()
    {
        var pages = new CountingPages(Page1, Page2);
        PassageIndex index = PassageMatcher.Index(pages);

        for (int row = 0; row < 30; row++)
        {
            PassageMatcher.Check(["Basic Docker knowledge.", "Led a team of four engineers."], index, pagesNumbered: true).Accepted.Count.ShouldBe(2);
        }

        pages.Reads.ShouldBe(1);
    }
}
