using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>Spec 0018, AC-1 and AC-4: the rows a person sees as Uncertain — the newest human verdict where there is one, else the shown verdict.</summary>
public sealed class UncertainRowsTests
{
    internal static OpenedMatchRow Row(int place, MatchVerdict shown, MatchVerdict? human, string text = "Criterion", string explanation = "The CV does not say.", params string[] passages) =>
        new(new MatchCriterion(Guid.NewGuid(), $"{text} {place}", CriterionType.Required, "Ask in the interview."), place, shown, human,
            new MatchEvidence(explanation, [.. passages.Select(p => new AcceptedPassage(p, 1))]));

    [Theory]
    [InlineData(MatchVerdict.Uncertain, null, true)]
    [InlineData(MatchVerdict.Met, MatchVerdict.Uncertain, true)]
    [InlineData(MatchVerdict.Uncertain, MatchVerdict.Met, false)]
    [InlineData(MatchVerdict.NotMet, null, false)]
    [InlineData(MatchVerdict.Met, null, false)]
    [InlineData(MatchVerdict.Uncertain, MatchVerdict.NotMet, false)]
    [InlineData(MatchVerdict.NotMet, MatchVerdict.Uncertain, true)]
    public void AC1_a_row_is_uncertain_as_a_person_sees_it(MatchVerdict shown, MatchVerdict? human, bool expected)
    {
        UncertainRows.IsUncertainAsSeen(shown, human).ShouldBe(expected);
    }

    [Fact]
    public void AC1_of_the_four_rows_of_the_example_exactly_the_first_two_get_questions_in_order()
    {
        OpenedMatchRow engineUncertain = Row(1, MatchVerdict.Uncertain, null);
        OpenedMatchRow humanUncertain = Row(2, MatchVerdict.Met, MatchVerdict.Uncertain);
        OpenedMatchRow humanMet = Row(3, MatchVerdict.Uncertain, MatchVerdict.Met);
        OpenedMatchRow notMet = Row(4, MatchVerdict.NotMet, null);

        UncertainRows.Of([notMet, humanMet, humanUncertain, engineUncertain]).ShouldBe([engineUncertain, humanUncertain]);
    }

    [Fact]
    public void AC4_an_engine_uncertain_overruled_by_a_human_met_counts_as_none()
    {
        UncertainRows.Of([Row(1, MatchVerdict.Uncertain, MatchVerdict.Met), Row(2, MatchVerdict.Met, null)]).ShouldBeEmpty();
    }
}
