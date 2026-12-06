using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>Spec 0017, AC-2: the one rule a comparison cell adds to spec 0016's card row — the effective verdict.</summary>
public sealed class ComparisonCellTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    private static MatchRowView Row(MatchVerdict shown, bool passageNotFound = false, HumanVerdictView? human = null) =>
        new(Guid.NewGuid(), 1, "Production Kubernetes", CriterionType.Required, shown, passageNotFound, "Only basic Docker is listed.", [new MatchPassageView("Basic Docker knowledge.", 2)], human);

    [Theory]
    [InlineData(MatchVerdict.Met)]
    [InlineData(MatchVerdict.NotMet)]
    [InlineData(MatchVerdict.Uncertain)]
    public void AC2_without_a_human_verdict_the_cell_shows_the_verdict_the_card_shows_for_the_engine_s_row(MatchVerdict shown)
    {
        MatchRowView row = Row(shown);

        ComparisonCellView cell = ComparisonCells.Of(row);

        (cell.CriterionId, cell.Verdict, cell.ByPerson).ShouldBe((row.CriterionId, shown, false));
        cell.Evidence.ShouldBeSameAs(row, "the card's own row is the cell's evidence");
    }

    [Fact]
    public void AC2_a_row_shown_uncertain_because_its_passage_was_not_found_is_uncertain_in_the_cell_with_the_line()
    {
        ComparisonCellView cell = ComparisonCells.Of(Row(MatchVerdict.Uncertain, passageNotFound: true));

        (cell.Verdict, cell.ByPerson, cell.Evidence.PassageNotFound).ShouldBe((MatchVerdict.Uncertain, false, true));
    }

    [Theory]
    [InlineData(MatchVerdict.NotMet, MatchVerdict.Met)]
    [InlineData(MatchVerdict.Met, MatchVerdict.NotMet)]
    [InlineData(MatchVerdict.Uncertain, MatchVerdict.Uncertain)]
    public void AC2_a_human_verdict_is_the_cell_s_verdict_marked_by_a_person_and_the_engine_s_shown_verdict_stays_in_the_evidence(MatchVerdict engine, MatchVerdict human)
    {
        var person = new HumanVerdictView(human, "Checked in the interview.", "Deniz Aksoy", At);

        ComparisonCellView cell = ComparisonCells.Of(Row(engine, human: person));

        (cell.Verdict, cell.ByPerson).ShouldBe((human, true));
        (cell.Evidence.Verdict, cell.Evidence.HumanVerdict).ShouldBe((engine, person));
    }

    [Fact]
    public void AC5_the_text_form_names_the_cell_only()
    {
        ComparisonCellView cell = ComparisonCells.Of(Row(MatchVerdict.Met, human: new HumanVerdictView(MatchVerdict.Met, "A note with a secret phrase.", "Deniz Aksoy", At)));

        cell.ToString().ShouldNotContain("Docker");
        cell.ToString().ShouldNotContain("secret phrase");
        cell.ToString().ShouldNotContain("Deniz");
    }
}
