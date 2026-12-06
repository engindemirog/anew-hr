using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>
/// Spec 0016, AC-2: an answer that does not have exactly one row per criterion, each criterion once, only the three
/// verdicts, and explanations of 1–500 characters is not an answer (BR-05). The strict reader refuses a verdict outside
/// the three; the coverage check refuses the rest.
/// </summary>
public sealed class MatchAnswerCheckTests
{
    private static MatchAnswerRow Row(int number, MatchVerdict verdict = MatchVerdict.Met, string? explanation = null, params string[] passages) =>
        new(number, verdict, explanation ?? "The CV states it.", passages);

    [Fact]
    public void AC2_one_row_per_criterion_in_any_order_covers_the_criteria()
    {
        new MatchAssessmentAnswer([Row(2), Row(1), Row(3, MatchVerdict.Uncertain)]).Covers(3).ShouldBeTrue();
    }

    public static TheoryData<string, MatchAssessmentAnswer> Invalid => new()
    {
        { "missing criterion", new MatchAssessmentAnswer([Row(1), Row(2)]) },
        { "repeated criterion", new MatchAssessmentAnswer([Row(1), Row(2), Row(2)]) },
        { "unknown number", new MatchAssessmentAnswer([Row(1), Row(2), Row(4)]) },
        { "number zero", new MatchAssessmentAnswer([Row(0), Row(1), Row(2)]) },
        { "extra row", new MatchAssessmentAnswer([Row(1), Row(2), Row(3), Row(4)]) },
        { "empty explanation", new MatchAssessmentAnswer([Row(1), Row(2), Row(3, explanation: "")]) },
        { "blank explanation", new MatchAssessmentAnswer([Row(1), Row(2), Row(3, explanation: "   ")]) },
        { "501-character explanation", new MatchAssessmentAnswer([Row(1), Row(2), Row(3, explanation: new string('x', 501))]) },
        { "verdict outside the three", new MatchAssessmentAnswer([Row(1), Row(2), Row(3, (MatchVerdict)7)]) },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void AC2_an_answer_breaking_coverage_or_lengths_is_invalid(string kind, MatchAssessmentAnswer answer)
    {
        answer.Covers(3).ShouldBeFalse(kind);
    }

    [Fact]
    public void AC2_a_500_character_explanation_counted_in_code_points_is_valid()
    {
        new MatchAssessmentAnswer([Row(1, explanation: string.Concat(Enumerable.Repeat("😀", 500)))]).Covers(1).ShouldBeTrue();
        new MatchAssessmentAnswer([Row(1, explanation: string.Concat(Enumerable.Repeat("😀", 501)))]).Covers(1).ShouldBeFalse();
    }

    [Theory]
    [InlineData("""{"rows":[{"criterionNumber":1,"verdict":"partlyMet","explanation":"x","passages":[]}]}""")]
    [InlineData("""{"rows":[{"criterionNumber":1,"verdict":"Met","explanation":"x","passages":[]}]}""")]
    [InlineData("""{"rows":[{"criterionNumber":1,"verdict":"met","explanation":"x"}]}""")]
    [InlineData("""{"rows":[{"criterionNumber":1,"verdict":"met","explanation":"x","passages":[],"score":3}]}""")]
    public void AC2_a_verdict_outside_the_three_or_a_wrong_shape_is_not_read(string text)
    {
        StrictAnswerReader.TryRead(text, out MatchAssessmentAnswer? _).ShouldBeFalse(text);
    }

    [Fact]
    public void AC2_the_three_verdicts_are_read_by_their_exact_names()
    {
        StrictAnswerReader.TryRead(
            """{"rows":[{"criterionNumber":1,"verdict":"met","explanation":"x","passages":["a"]},{"criterionNumber":2,"verdict":"notMet","explanation":"y","passages":[]},{"criterionNumber":3,"verdict":"uncertain","explanation":"z","passages":[]}]}""",
            out MatchAssessmentAnswer? answer).ShouldBeTrue();

        answer!.Rows.Select(r => r.Verdict).ShouldBe([MatchVerdict.Met, MatchVerdict.NotMet, MatchVerdict.Uncertain]);
    }

    [Fact]
    public void AC9_the_text_forms_hold_no_engine_words()
    {
        var answer = new MatchAssessmentAnswer([Row(1, MatchVerdict.Met, "Distinctive explanation words", "Distinctive passage words")]);

        string text = answer + " " + answer.Rows[0];

        text.ShouldNotContain("Distinctive");
    }

    [Fact]
    public void L3_thirty_rows_over_a_100000_character_CV_are_checked_within_a_bound()
    {
        var page = new System.Text.StringBuilder();
        for (int i = 0; page.Length < 100_000; i++)
        {
            page.Append("word").Append(i).Append(i % 12 == 11 ? ".\n" : " ");
        }

        string text = page.ToString();
        string[] tail = [text[^400..^300], text[^300..^200], text[^200..^100]];
        MatchAssessmentInput input = MatchAssessmentInput.Of(
            new MaskedCvText(Guid.NewGuid(), true, [new MaskedCvPage(1, text)]),
            [.. Enumerable.Range(1, 30).Select(n => new MatchCriterion(Guid.NewGuid(), "Criterion " + n, Domain.Recruiting.CriterionType.Required, "A note."))],
            "en");
        string explanation = string.Join(' ', Enumerable.Range(0, 80).Select(i => "other" + i))[..500];
        var answer = new MatchAssessmentAnswer([.. Enumerable.Range(1, 30).Select(n => Row(n, MatchVerdict.Met, explanation, tail))]);
        var timer = System.Diagnostics.Stopwatch.StartNew();

        bool satisfies = answer.Satisfies(input);

        timer.Stop();
        satisfies.ShouldBeTrue();
        timer.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }
}
