using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.MatchAssessments;
using Shouldly;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>
/// Spec 0018, AC-2 (plan amendment A-4): a suggestion is set aside — counted, never shown — when its criterion was not sent,
/// a length or line rule fails, it holds an ambiguous character or quotes the masked CV outside its row's passages, it
/// repeats a kept question, it is over a limit (rules); or it touches a protected characteristic (its own count). Bounds
/// on both sides of every limit.
/// </summary>
public sealed class SuggestionFilterTests
{
    private const string Page = "Senior backend developer.\nRan nightly batch loads into PostgreSQL and tuned the slowest queries.\nLed a team of four engineers.";
    private const string Passage = "Led a team of four engineers.";
    private const string Listen = "Names the team size and the decisions taken.";

    private static readonly ExplanationQuoteCheck Cv = ExplanationQuoteCheck.Of([Page]);

    private static readonly FilterCriterion Leadership = new(2, Guid.NewGuid(), "Team leadership", "Ask for an example.", [Passage]);
    private static readonly FilterCriterion Kubernetes = new(5, Guid.NewGuid(), "Production Kubernetes", "Ask about clusters.", []);

    private static FilteredSuggestions Filter(params SuggestedQuestion[] suggestions) =>
        SuggestionFilter.Apply(suggestions, [Leadership, Kubernetes], Cv, ProtectedWords.Product);

    private static SuggestedQuestion Q(string question, string listenFor = Listen, int criterion = 2) => new(criterion, question, listenFor);

    private static string Of(int length) => new string('a', length - 1) + "?";

    [Fact]
    public void AC1_a_plain_suggestion_is_kept_with_its_criterion_in_the_engine_s_order()
    {
        FilteredSuggestions result = Filter(Q("How did you set the team's goals?"), Q("Which clusters did you run in production?", criterion: 5));

        result.Kept.Select(k => (k.CriterionId, k.Question)).ShouldBe([(Leadership.CriterionId, "How did you set the team's goals?"), (Kubernetes.CriterionId, "Which clusters did you run in production?")]);
        (result.SetAsideByRules, result.SetAsideProtected).ShouldBe((0, 0));
    }

    [Fact]
    public void AC2_a_criterion_that_was_not_sent_is_set_aside()
    {
        Filter(Q("How did you set the team's goals?", criterion: 3)).ShouldBe(new FilteredSuggestions([], 1, 0), FilteredComparer.Instance);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(500, true)]
    [InlineData(9, false)]
    [InlineData(501, false)]
    public void AC2_a_question_is_10_to_500_characters(int length, bool kept)
    {
        FilteredSuggestions result = Filter(Q(Of(length)));
        result.Kept.Count.ShouldBe(kept ? 1 : 0);
        result.SetAsideByRules.ShouldBe(kept ? 0 : 1);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(300, true)]
    [InlineData(9, false)]
    [InlineData(301, false)]
    public void AC2_a_listen_for_line_is_10_to_300_characters(int length, bool kept)
    {
        Filter(Q("How did you set the team's goals?", Of(length))).Kept.Count.ShouldBe(kept ? 1 : 0);
    }

    [Fact]
    public void AC2_lengths_are_measured_after_normalization_and_in_code_points()
    {
        Filter(Q("     " + Of(9) + "     ")).Kept.ShouldBeEmpty(); // padding does not carry 9 past the bound (Known traps)
        Filter(Q("Why   so\tmany  spaces?")).Kept.Single().Question.ShouldBe("Why so many spaces?");
        string emoji = string.Concat(Enumerable.Repeat("👍", 10)); // 10 code points, 20 UTF-16 units
        Filter(Q(emoji)).Kept.Count.ShouldBe(1);
        Filter(Q(string.Concat(Enumerable.Repeat("👍", 501)))).Kept.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("How did you\nset the goals?")]
    [InlineData("How did you\rset the goals?")]
    [InlineData("How did you\u2028set the goals?")]
    [InlineData("How did you\u0085set the goals?")]
    public void AC2_a_line_break_in_the_question_is_set_aside(string question)
    {
        Filter(Q(question)).SetAsideByRules.ShouldBe(1);
    }

    [Fact]
    public void AC2_a_line_break_in_the_listen_for_line_is_set_aside()
    {
        Filter(Q("How did you set the team's goals?", "Names the team\nand the decisions.")).SetAsideByRules.ShouldBe(1);
    }

    [Theory]
    [InlineData(0x200B)] // zero-width space
    [InlineData(0x00AD)] // soft hyphen
    [InlineData(0x2060)] // word joiner
    [InlineData(0x0007)] // control character
    [InlineData(0xD800)] // unpaired surrogate
    public void A4_an_ambiguous_character_is_set_aside_not_interpreted(int character)
    {
        Filter(Q("How did you set the" + (char)character + "team goals?")).ShouldBe(new FilteredSuggestions([], 1, 0), FilteredComparer.Instance);
    }

    [Fact]
    public void A4_an_invisible_character_cannot_hide_a_protected_word()
    {
        // Counted by the rules, before the word check runs on it.
        Filter(Q("What is your a\u200Bge today, roughly?")).ShouldBe(new FilteredSuggestions([], 1, 0), FilteredComparer.Instance);
    }

    [Fact]
    public void A4_five_CV_words_outside_the_row_s_passages_are_set_aside()
    {
        Filter(Q("You tuned the slowest queries, how?", criterion: 2)).Kept.Count.ShouldBe(1); // three words only
        Filter(Q("Into PostgreSQL and tuned the slowest queries: how did you measure it?")).SetAsideByRules.ShouldBe(1);
        Filter(Q("How did you measure it?", "Explains how they tuned the slowest queries.")).Kept.Count.ShouldBe(1);
        Filter(Q("How did you measure it?", "Explains loads into PostgreSQL and tuned the slowest queries.")).SetAsideByRules.ShouldBe(1);
    }

    [Fact]
    public void A4_a_question_may_echo_a_passage_of_its_own_criterion_but_not_of_another()
    {
        Filter(Q("You led a team of four engineers: how did you hire them?", criterion: 2)).Kept.Count.ShouldBe(1);
        Filter(Q("You led a team of four engineers: which clusters did they run?", criterion: 5)).SetAsideByRules.ShouldBe(1);
    }

    [Fact]
    public void AC2_a_repeated_question_is_set_aside_trimmed_and_case_ignored()
    {
        FilteredSuggestions result = Filter(Q("How did you set the team's goals?"), Q("  HOW did you set the TEAM'S goals?  "), Q("How did you set the team's goals?", criterion: 5));
        result.Kept.Count.ShouldBe(1);
        result.SetAsideByRules.ShouldBe(2);
    }

    [Fact]
    public void AC2_the_fourth_for_a_criterion_is_set_aside()
    {
        FilteredSuggestions result = Filter([.. Enumerable.Range(1, 4).Select(i => Q($"Question number {i} about the team?"))]);
        result.Kept.Count.ShouldBe(3);
        result.SetAsideByRules.ShouldBe(1);
    }

    [Fact]
    public void AC2_the_thirty_first_in_the_answer_is_set_aside()
    {
        FilterCriterion[] many = [.. Enumerable.Range(1, 11).Select(n => new FilterCriterion(n, Guid.NewGuid(), $"Skill {n}", "Ask.", []))];
        SuggestedQuestion[] suggestions = [.. many.SelectMany(c => Enumerable.Range(1, 3).Select(i => new SuggestedQuestion(c.Number, $"Question {i} about skill {c.Number}?", Listen)))];

        FilteredSuggestions result = SuggestionFilter.Apply(suggestions, many, Cv, ProtectedWords.Product);

        suggestions.Length.ShouldBe(33);
        result.Kept.Count.ShouldBe(30);
        result.SetAsideByRules.ShouldBe(3);
    }

    [Theory]
    [InlineData("How old are you now, and how many teams did you lead?", Listen)]
    [InlineData("How did you set the team's goals?", "Mentions whether the person is married.")]
    [InlineData("Ekibi yönetirken yaşınız kaçtı?", Listen)]
    [InlineData("Ekip hedeflerini nasıl belirlediniz?", "Hamile kalma planı olup olmadığı.")]
    public void AC2_a_protected_word_in_question_or_listen_for_is_set_aside_on_its_own_count(string question, string listenFor)
    {
        Filter(Q(question, listenFor)).ShouldBe(new FilteredSuggestions([], 0, 1), FilteredComparer.Instance);
    }

    [Fact]
    public void AC2_a_protected_suggestion_takes_no_place_under_the_limit()
    {
        FilteredSuggestions result = Filter(Q("Are you married, and who leads?"), Q("First team question here?"), Q("Second team question here?"), Q("Third team question here?"));
        result.Kept.Count.ShouldBe(3);
        (result.SetAsideByRules, result.SetAsideProtected).ShouldBe((0, 1));
    }

    [Fact]
    public void AC2_manage_is_kept_and_a_word_of_the_criterion_itself_is_kept()
    {
        Filter(Q("How did you manage the team's goals?")).Kept.Count.ShouldBe(1);
        FilterCriterion health = new(7, Guid.NewGuid(), "Software for illness classification", "Ask about coding systems.", []);
        SuggestionFilter.Apply([new SuggestedQuestion(7, "Which illness classification did you code?", Listen)], [health], Cv, ProtectedWords.Product).Kept.Count.ShouldBe(1);
    }

    private sealed class FilteredComparer : IEqualityComparer<FilteredSuggestions>
    {
        public static readonly FilteredComparer Instance = new();

        public bool Equals(FilteredSuggestions? x, FilteredSuggestions? y) =>
            x is not null && y is not null && x.Kept.Count == y.Kept.Count && x.SetAsideByRules == y.SetAsideByRules && x.SetAsideProtected == y.SetAsideProtected;

        public int GetHashCode(FilteredSuggestions obj) => obj.Kept.Count;
    }
}
