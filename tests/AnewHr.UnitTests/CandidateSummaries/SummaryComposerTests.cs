using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.CandidateSummaries;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.CandidateSummaries;

/// <summary>
/// Spec 0019, AC-2 and AC-3 on the composing side: the fixed rules of <i>Still open</i> and <i>Findings differ</i>, the
/// blocks' order (every <i>Must-have</i> first, each group in the position's order), the at-a-glance values, the stale marks,
/// and the states that carry no verdict. Pure: records in, a summary out. Synthetic people only.
/// </summary>
public sealed class SummaryComposerTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Application = Guid.NewGuid();
    private static readonly DateTimeOffset AssessedAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ayse = Guid.NewGuid();
    private static readonly Guid Mert = Guid.NewGuid();
    private static readonly Guid Hr = Guid.NewGuid();

    private static readonly MatchCriterion CSharp = new(Guid.NewGuid(), "5+ years of C#", CriterionType.Required, "Experience section.");
    private static readonly MatchCriterion English = new(Guid.NewGuid(), "Fluent English", CriterionType.Preferred, "Interview in English.");
    private static readonly MatchCriterion Kubernetes = new(Guid.NewGuid(), "Production Kubernetes", CriterionType.Required, "Ask about clusters.");
    private static readonly MatchCriterion Leadership = new(Guid.NewGuid(), "Team leadership", CriterionType.Required, "Ask for an example.");
    private static readonly MatchCriterion Testing = new(Guid.NewGuid(), "Automated testing", CriterionType.Preferred, "Ask about a test suite.");

    /// <summary>The position's order: a Nice-to-have first, to show the Must-have-first rule.</summary>
    private static readonly IReadOnlyList<MatchCriterion> Criteria = [English, CSharp, Kubernetes, Testing, Leadership];

    private static readonly IReadOnlyDictionary<Guid, string> Names = new Dictionary<Guid, string> { [Ayse] = "Ayşe Örnek", [Mert] = "Mert Deneme", [Hr] = "Deniz Örnek" };

    private static MatchRowView Row(MatchCriterion criterion, int place, MatchVerdict verdict, MatchVerdict? human = null, bool notFound = false) => new(
        criterion.Id, place, criterion.Text, criterion.Type, verdict, notFound, $"Explanation for {criterion.Text}.",
        verdict == MatchVerdict.Uncertain ? [] : [new MatchPassageView("Six years of C# and .NET in production.", 1)],
        human is null ? null : new HumanVerdictView(human.Value, "Checked in the phone screen.", "Deniz Örnek", AssessedAt.AddHours(2)));

    private static MatchAssessmentDetails Assessed(params MatchRowView[] rows) => new(
        Guid.NewGuid(), "claude-opus-5-5", "1.4.0/match-1", false, AssessedAt, "Deniz Örnek", MatchEvidenceState.Present, new MatchSummaryView(2, rows.Length, 1, 1), rows);

    private static MatchAssessmentDetails Deleted(MatchEvidenceState state, bool earlier = false) => new(
        Guid.NewGuid(), "claude-opus-5-5", "1.4.0/match-1", earlier, AssessedAt, "Deniz Örnek", state, null, []);

    private static StoredScorecard Card(Guid author, DateTimeOffset at, params (MatchCriterion Criterion, InterviewFinding Finding, string? Note)[] findings)
    {
        var scorecard = new InterviewScorecard(Guid.NewGuid(), Tenant, Application, author, DateOnly.FromDateTime(at.UtcDateTime), null, at);
        return new StoredScorecard(
            scorecard,
            [.. findings.Select((f, i) => new ScorecardFinding(scorecard.Id, Tenant, f.Criterion.Id, i + 1, f.Finding))],
            findings.Where(f => f.Note is not null).ToDictionary(f => f.Criterion.Id, f => f.Note!));
    }

    private static InterviewKitQuestion Question(MatchCriterion criterion, string question, string? listenFor = null) =>
        new(Guid.NewGuid(), Tenant, Application, criterion.Id, KitQuestionOrigin.Human, null, question, listenFor, Hr, AssessedAt);

    private static SummaryContent Compose(MatchAssessmentDetails? assessment, IReadOnlyList<StoredScorecard>? scorecards = null, IReadOnlyList<InterviewKitQuestion>? questions = null, IReadOnlyList<MatchCriterion>? criteria = null) =>
        SummaryComposer.Compose(criteria ?? Criteria, assessment, questions ?? [], scorecards ?? [], Names);

    private static SummaryBlockView Block(SummaryContent content, MatchCriterion criterion) => content.Blocks.Single(b => b.CriterionId == criterion.Id);

    [Fact]
    public void AC1_blocks_list_every_Must_have_first_then_every_Nice_to_have_each_group_in_the_positions_order()
    {
        SummaryContent content = Compose(null);

        content.Blocks.Select(b => b.Text).ShouldBe(["5+ years of C#", "Production Kubernetes", "Team leadership", "Fluent English", "Automated testing"]);
        content.Blocks.Select(b => b.Type).ShouldBe([CriterionType.Required, CriterionType.Required, CriterionType.Required, CriterionType.Preferred, CriterionType.Preferred]);
    }

    [Fact]
    public void AC1_a_block_carries_the_cards_row_as_a_comparison_cell_the_human_verdict_over_the_engines()
    {
        MatchRowView overridden = Row(Kubernetes, 2, MatchVerdict.NotMet, human: MatchVerdict.Met);
        MatchRowView engine = Row(CSharp, 1, MatchVerdict.Met);

        SummaryContent content = Compose(Assessed(engine, overridden));

        Block(content, Kubernetes).Evidence.ShouldBe(ComparisonCells.Of(overridden));
        (Block(content, Kubernetes).Evidence!.Verdict, Block(content, Kubernetes).Evidence!.ByPerson, Block(content, Kubernetes).Evidence!.Evidence.Verdict)
            .ShouldBe((MatchVerdict.Met, true, MatchVerdict.NotMet));
        Block(content, CSharp).Evidence.ShouldBe(ComparisonCells.Of(engine));
        Block(content, English).Evidence.ShouldBeNull("a criterion the assessment did not read is not assessed");
    }

    [Fact]
    public void AC2_an_engine_uncertain_row_with_only_still_unclear_and_not_covered_findings_is_still_open()
    {
        SummaryContent content = Compose(
            Assessed(Row(CSharp, 1, MatchVerdict.Uncertain)),
            [Card(Ayse, AssessedAt.AddDays(1), (CSharp, InterviewFinding.StillUnclear, null)), Card(Mert, AssessedAt.AddDays(2), (CSharp, InterviewFinding.NotCovered, null))]);

        Block(content, CSharp).StillOpen.ShouldBeTrue();
        content.StillOpen.ShouldContain(CSharp.Id);
        Block(content, CSharp).FindingsDiffer.ShouldBeFalse("Still unclear and Not covered differ from nothing");
    }

    [Theory]
    [InlineData(InterviewFinding.Met)]
    [InlineData(InterviewFinding.NotMet)]
    public void AC2_one_interviewers_met_or_not_met_closes_an_uncertain_row(InterviewFinding finding)
    {
        SummaryContent content = Compose(
            Assessed(Row(CSharp, 1, MatchVerdict.Uncertain)),
            [Card(Ayse, AssessedAt.AddDays(1), (CSharp, finding, "Described two production services in detail.")), Card(Mert, AssessedAt.AddDays(2), (CSharp, InterviewFinding.StillUnclear, null))]);

        Block(content, CSharp).StillOpen.ShouldBeFalse();
        content.StillOpen.ShouldNotContain(CSharp.Id);
    }

    [Theory]
    [InlineData(MatchVerdict.Met, null)]
    [InlineData(MatchVerdict.NotMet, null)]
    [InlineData(MatchVerdict.Uncertain, MatchVerdict.Met)]
    [InlineData(MatchVerdict.Uncertain, MatchVerdict.NotMet)]
    public void AC2_a_met_or_not_met_effective_verdict_is_never_still_open(MatchVerdict engine, MatchVerdict? human)
    {
        SummaryContent content = Compose(
            Assessed(Row(CSharp, 1, engine, human)),
            [Card(Ayse, AssessedAt.AddDays(1), (CSharp, InterviewFinding.StillUnclear, null))]);

        Block(content, CSharp).StillOpen.ShouldBeFalse();
    }

    [Fact]
    public void AC2_a_row_a_person_turned_uncertain_is_still_open()
    {
        SummaryContent content = Compose(Assessed(Row(CSharp, 1, MatchVerdict.Met, MatchVerdict.Uncertain)));

        Block(content, CSharp).StillOpen.ShouldBeTrue();
    }

    [Fact]
    public void AC2_a_row_shown_uncertain_for_a_missing_passage_is_still_open()
    {
        SummaryContent content = Compose(Assessed(Row(CSharp, 1, MatchVerdict.Uncertain, notFound: true)));

        Block(content, CSharp).StillOpen.ShouldBeTrue();
    }

    [Fact]
    public void AC2_a_met_effective_verdict_with_one_interviewers_not_met_is_listed_under_findings_differ_with_every_source_kept()
    {
        SummaryContent content = Compose(
            Assessed(Row(CSharp, 1, MatchVerdict.Met)),
            [Card(Ayse, AssessedAt.AddDays(1), (CSharp, InterviewFinding.NotMet, "Could not describe a production service."))]);

        SummaryBlockView block = Block(content, CSharp);
        block.FindingsDiffer.ShouldBeTrue();
        content.FindingsDiffer.ShouldBe([CSharp.Id]);
        block.Evidence!.Verdict.ShouldBe(MatchVerdict.Met);
        block.Findings.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            f => f.Interviewer.ShouldBe("Ayşe Örnek"),
            f => f.Finding.ShouldBe(InterviewFinding.NotMet),
            f => f.Note.ShouldBe("Could not describe a production service."));
    }

    [Fact]
    public void AC2_two_interviewers_met_and_not_met_are_listed_under_findings_differ_each_named()
    {
        SummaryContent content = Compose(
            Assessed(Row(Leadership, 3, MatchVerdict.Uncertain)),
            [
                Card(Mert, AssessedAt.AddDays(2), (Leadership, InterviewFinding.NotMet, "No example of leading people was given.")),
                Card(Ayse, AssessedAt.AddDays(1), (Leadership, InterviewFinding.Met, "Led a team of four for two years.")),
            ]);

        SummaryBlockView block = Block(content, Leadership);
        (block.FindingsDiffer, block.StillOpen).ShouldBe((true, false));
        block.Findings.Select(f => (f.Interviewer, f.Finding)).ShouldBe([("Mert Deneme", InterviewFinding.NotMet), ("Ayşe Örnek", InterviewFinding.Met)], "newest scorecard first, never by finding");
    }

    [Fact]
    public void AC2_an_engine_not_met_overridden_by_a_human_met_with_no_findings_does_not_differ()
    {
        SummaryContent content = Compose(Assessed(Row(Kubernetes, 2, MatchVerdict.NotMet, MatchVerdict.Met)));

        (Block(content, Kubernetes).FindingsDiffer, Block(content, Kubernetes).StillOpen).ShouldBe((false, false));
        content.FindingsDiffer.ShouldBeEmpty();
    }

    [Fact]
    public void AC2_an_engine_not_met_overridden_by_a_human_met_differs_only_when_a_finding_says_not_met()
    {
        SummaryContent agreeing = Compose(
            Assessed(Row(Kubernetes, 2, MatchVerdict.NotMet, MatchVerdict.Met)),
            [Card(Ayse, AssessedAt.AddDays(1), (Kubernetes, InterviewFinding.Met, "Ran three production clusters."))]);
        SummaryContent differing = Compose(
            Assessed(Row(Kubernetes, 2, MatchVerdict.NotMet, MatchVerdict.Met)),
            [Card(Ayse, AssessedAt.AddDays(1), (Kubernetes, InterviewFinding.NotMet, "Only used a local cluster."))]);

        Block(agreeing, Kubernetes).FindingsDiffer.ShouldBeFalse("the engine's overridden verdict is not itself a difference");
        Block(differing, Kubernetes).FindingsDiffer.ShouldBeTrue();
    }

    [Fact]
    public void AC2_both_lists_follow_the_blocks_order_and_the_glance_counts_them()
    {
        SummaryContent content = Compose(
            Assessed(
                Row(English, 1, MatchVerdict.Uncertain),
                Row(CSharp, 2, MatchVerdict.Met),
                Row(Kubernetes, 3, MatchVerdict.Uncertain),
                Row(Testing, 4, MatchVerdict.NotMet),
                Row(Leadership, 5, MatchVerdict.Uncertain)),
            [
                Card(Ayse, AssessedAt.AddDays(1), (English, InterviewFinding.StillUnclear, null), (CSharp, InterviewFinding.NotMet, "No production service was named."), (Testing, InterviewFinding.Met, "Wrote the team's test suite.")),
            ]);

        content.StillOpen.ShouldBe([Kubernetes.Id, Leadership.Id, English.Id], "Must-have first, each group in the position's order");
        content.FindingsDiffer.ShouldBe([CSharp.Id, Testing.Id]);
        content.Blocks.Where(b => b.StillOpen).Select(b => b.CriterionId).ShouldBe(content.StillOpen);
        content.Blocks.Where(b => b.FindingsDiffer).Select(b => b.CriterionId).ShouldBe(content.FindingsDiffer);
    }

    [Fact]
    public void AC2_findings_keep_the_scorecards_order_as_stored_newest_first_whatever_they_say()
    {
        StoredScorecard older = Card(Ayse, AssessedAt.AddDays(1), (CSharp, InterviewFinding.Met, "Described two production services."));
        StoredScorecard newer = Card(Mert, AssessedAt.AddDays(3), (CSharp, InterviewFinding.NotCovered, null));

        SummaryContent content = Compose(Assessed(Row(CSharp, 1, MatchVerdict.Uncertain)), [newer, older]);

        Block(content, CSharp).Findings.Select(f => f.ScorecardId).ShouldBe([newer.Scorecard.Id, older.Scorecard.Id], "a Met finding is not moved ahead of a Not covered one");
        content.Interviews.Select(i => i.ScorecardId).ShouldBe([newer.Scorecard.Id, older.Scorecard.Id]);
    }

    [Fact]
    public void AC3_not_assessed_every_block_without_a_verdict_and_every_criterion_without_a_met_or_not_met_finding_is_open()
    {
        SummaryContent content = Compose(null, [Card(Ayse, AssessedAt, (CSharp, InterviewFinding.Met, "Described two production services."), (Kubernetes, InterviewFinding.StillUnclear, null))]);

        content.Glance.Evidence.ShouldBe(SummaryEvidenceState.NotAssessed);
        content.Glance.Assessment.ShouldBeNull();
        content.Blocks.ShouldAllBe(b => b.Evidence == null);
        content.StillOpen.ShouldBe([Kubernetes.Id, Leadership.Id, English.Id, Testing.Id]);
        Block(content, CSharp).Findings.ShouldHaveSingleItem().BeforeAssessment.ShouldBeFalse("there is no assessment to be before");
    }

    [Theory]
    [InlineData(MatchEvidenceState.CvReplaced, SummaryEvidenceState.CvReplaced)]
    [InlineData(MatchEvidenceState.CvRemoved, SummaryEvidenceState.CvRemoved)]
    public void AC3_evidence_deleted_no_block_carries_a_verdict_and_interview_findings_stay(MatchEvidenceState deleted, SummaryEvidenceState shown)
    {
        SummaryContent content = Compose(
            Deleted(deleted, earlier: true),
            [Card(Ayse, AssessedAt.AddDays(1), (CSharp, InterviewFinding.NotMet, "No production service was named."))]);

        (content.Glance.Evidence, content.Glance.Assessment, content.Glance.EarlierEngineVersion).ShouldBe((shown, (MatchSummaryView?)null, true));
        content.Blocks.ShouldAllBe(b => b.Evidence == null);
        Block(content, CSharp).Findings.ShouldHaveSingleItem().Note.ShouldBe("No production service was named.");
        content.StillOpen.ShouldNotContain(CSharp.Id);
        content.StillOpen.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData(MatchEvidenceState.CvReplaced)]
    [InlineData(MatchEvidenceState.CvRemoved)]
    public void AC3_evidence_deleted_the_composer_itself_shows_no_verdict_even_when_the_assessment_still_carries_rows(MatchEvidenceState deleted)
    {
        // VERIFY round 1, Info-3 (break B13): spec 0016's reading answers no rows once the evidence is deleted, so the
        // composer's own guard is a second line. Fed rows and a summary anyway, it shows none of them and counts none.
        MatchAssessmentDetails withRows = Assessed(Row(CSharp, 1, MatchVerdict.Met), Row(Kubernetes, 2, MatchVerdict.NotMet, human: MatchVerdict.Met)) with { Evidence = deleted };

        SummaryContent content = Compose(withRows, [Card(Ayse, AssessedAt.AddDays(1), (CSharp, InterviewFinding.NotMet, "No production service was named."))]);

        content.Blocks.ShouldAllBe(b => b.Evidence == null);
        content.Glance.Assessment.ShouldBeNull();
        content.FindingsDiffer.ShouldBeEmpty("a deleted assessment's Met is not a source");
        content.StillOpen.ShouldContain(Kubernetes.Id);
    }

    [Fact]
    public void AC3_with_no_scorecards_the_glance_says_no_interview_and_the_open_list_is_the_uncertain_rows()
    {
        SummaryContent content = Compose(Assessed(Row(CSharp, 1, MatchVerdict.Met), Row(Kubernetes, 2, MatchVerdict.Uncertain), Row(English, 3, MatchVerdict.NotMet), Row(Testing, 4, MatchVerdict.Met), Row(Leadership, 5, MatchVerdict.Uncertain)));

        (content.Glance.Interviews, content.Glance.LatestInterview).ShouldBe((0, (DateOnly?)null));
        content.Interviews.ShouldBeEmpty();
        content.Blocks.ShouldAllBe(b => b.Findings.Count == 0);
        content.StillOpen.ShouldBe([Kubernetes.Id, Leadership.Id]);
        content.FindingsDiffer.ShouldBeEmpty();
    }

    [Fact]
    public void AC3_the_glance_carries_the_cards_summary_and_the_earlier_engine_version_flag()
    {
        MatchAssessmentDetails details = Assessed(Row(CSharp, 1, MatchVerdict.Met)) with { EarlierEngineVersion = true };

        SummaryContent content = Compose(details);

        (content.Glance.Evidence, content.Glance.Assessment, content.Glance.EarlierEngineVersion).ShouldBe((SummaryEvidenceState.Assessed, details.Summary, true));
    }

    [Fact]
    public void AC3_a_scorecard_submitted_before_the_newest_assessment_is_marked_on_its_line_and_its_findings_and_both_are_shown()
    {
        StoredScorecard before = Card(Ayse, AssessedAt.AddMinutes(-1), (CSharp, InterviewFinding.Met, "Described two production services."));
        StoredScorecard after = Card(Mert, AssessedAt, (CSharp, InterviewFinding.Met, "Named the services and their load."));

        SummaryContent content = Compose(Assessed(Row(CSharp, 1, MatchVerdict.Uncertain)), [after, before]);

        content.Interviews.Select(i => (i.ScorecardId, i.BeforeAssessment)).ShouldBe([(after.Scorecard.Id, false), (before.Scorecard.Id, true)]);
        Block(content, CSharp).Findings.Select(f => (f.ScorecardId, f.BeforeAssessment)).ShouldBe([(after.Scorecard.Id, false), (before.Scorecard.Id, true)]);
    }

    [Fact]
    public void AC3_interviews_count_each_scorecards_findings_and_the_glance_names_the_latest_interview_date()
    {
        StoredScorecard card = Card(
            Ayse, AssessedAt.AddDays(2),
            (English, InterviewFinding.Met, "Held the interview in English."), (CSharp, InterviewFinding.NotMet, "No production service was named."),
            (Kubernetes, InterviewFinding.StillUnclear, null), (Testing, InterviewFinding.NotCovered, null), (Leadership, InterviewFinding.NotCovered, null));
        StoredScorecard earlier = Card(Mert, AssessedAt.AddDays(1), (CSharp, InterviewFinding.StillUnclear, null));

        SummaryContent content = Compose(null, [card, earlier]);

        content.Interviews[0].ShouldSatisfyAllConditions(
            i => i.Interviewer.ShouldBe("Ayşe Örnek"),
            i => i.InterviewDate.ShouldBe(new DateOnly(2026, 12, 3)),
            i => (i.Met, i.NotMet, i.StillUnclear, i.NotCovered).ShouldBe((1, 1, 1, 2)));
        (content.Glance.Interviews, content.Glance.LatestInterview).ShouldBe((2, (DateOnly?)new DateOnly(2026, 12, 3)));
    }

    [Fact]
    public void AC1_the_kits_questions_are_shown_per_criterion_in_the_order_added_and_none_of_a_removed_criterion()
    {
        var removed = new MatchCriterion(Guid.NewGuid(), "Removed criterion", CriterionType.Required, "Gone.");
        InterviewKitQuestion first = Question(CSharp, "Which production C# services did you own?", "Names services and years.");
        InterviewKitQuestion second = Question(CSharp, "How did you profile a slow .NET service?");
        InterviewKitQuestion other = Question(removed, "A question of a removed criterion?");

        SummaryContent content = Compose(null, questions: [first, other, second]);

        Block(content, CSharp).Questions.ShouldBe([new SummaryQuestionView(first.Id, first.Question, "Names services and years."), new SummaryQuestionView(second.Id, second.Question, null)]);
        Block(content, Kubernetes).Questions.ShouldBeEmpty();
        content.Blocks.SelectMany(b => b.Questions).ShouldNotContain(q => q.Id == other.Id);
    }

    [Fact]
    public void AC1_a_finding_on_a_removed_criterion_is_not_shown_and_does_not_count_toward_any_list()
    {
        var removed = new MatchCriterion(Guid.NewGuid(), "Removed criterion", CriterionType.Required, "Gone.");

        SummaryContent content = Compose(null, [Card(Ayse, AssessedAt, (removed, InterviewFinding.NotMet, "About a criterion no longer used."))]);

        content.Blocks.SelectMany(b => b.Findings).ShouldBeEmpty();
        content.FindingsDiffer.ShouldBeEmpty();
        content.Interviews.ShouldHaveSingleItem().NotMet.ShouldBe(1, "the line counts the scorecard as spec 0018 does");
    }

    [Fact]
    public void AC3_a_position_with_no_criteria_has_no_blocks_or_lists_and_keeps_its_interviews()
    {
        SummaryContent content = Compose(null, [Card(Ayse, AssessedAt)], criteria: []);

        (content.Blocks.Count, content.StillOpen.Count, content.FindingsDiffer.Count).ShouldBe((0, 0, 0));
        content.Interviews.ShouldHaveSingleItem();
    }

    [Fact]
    public void AC4_the_same_records_give_the_same_summary()
    {
        MatchAssessmentDetails details = Assessed(Row(CSharp, 1, MatchVerdict.Uncertain), Row(Kubernetes, 2, MatchVerdict.Met));
        StoredScorecard[] cards = [Card(Ayse, AssessedAt.AddDays(1), (CSharp, InterviewFinding.Met, "Described two production services.")), Card(Mert, AssessedAt.AddDays(1), (Kubernetes, InterviewFinding.NotMet, "Only used a local cluster."))];

        SummaryContent one = Compose(details, cards);
        SummaryContent two = Compose(details, cards);

        two.StillOpen.ShouldBe(one.StillOpen);
        two.FindingsDiffer.ShouldBe(one.FindingsDiffer);
        two.Interviews.ShouldBe(one.Interviews);
        two.Blocks.Select(b => b.Findings.Select(f => f.ScorecardId).ToList()).ShouldBe(one.Blocks.Select(b => b.Findings.Select(f => f.ScorecardId).ToList()));
    }
}
