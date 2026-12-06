using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Criteria;

/// <summary>
/// Spec 0014, AC-3 (BR-02 spirit, BR-05): of a shape-valid answer, a suggestion is set aside and counted — never shown,
/// never repaired — when its passage, text or note breaks the rules or its text repeats a kept one; the first 30 that pass
/// are kept in the engine's order, exactly as written. Boundary values sit on each limit.
/// </summary>
public sealed class CriteriaSuggestionRunTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 2, 0, TimeSpan.Zero);

    private const string PostingText = "Backend developer. You bring five years of C#.\nPostgreSQL in production. English is a plus.";

    private static Position Draft(string postingText = PostingText) =>
        Position.Create(Guid.NewGuid(), Guid.NewGuid(), 2026, 1, "Backend Developer", "Engineering", null, postingText, Guid.NewGuid(), Now);

    private static SuggestedCriterion Valid(string text = "5+ years of C#", string passage = "five years of C#", string note = "CV, experience section", CriterionType type = CriterionType.Required) =>
        new(text, type, note, passage);

    private static CriteriaSuggestionRun Run(Position position, params SuggestedCriterion[] answer) =>
        CriteriaSuggestionRun.FromAnswer(Guid.NewGuid(), position, Guid.NewGuid(), Now, "claude-opus-5-5", "1.4.0/criteria-suggestion-1", answer, Guid.NewGuid);

    private static CriteriaSuggestionRun Run(params SuggestedCriterion[] answer) => Run(Draft(), answer);

    [Fact]
    public void AC3_valid_suggestions_are_kept_in_the_engine_s_order_exactly_as_written()
    {
        Position position = Draft();
        Guid requestedBy = Guid.NewGuid();
        SuggestedCriterion first = Valid("  5+ years of C#  ", note: " CV \n experience ");
        SuggestedCriterion second = Valid("PostgreSQL in production", "PostgreSQL in production", "Interview", CriterionType.Preferred);

        CriteriaSuggestionRun run = CriteriaSuggestionRun.FromAnswer(Guid.NewGuid(), position, requestedBy, Now, "claude-opus-5-5", "1.4.0/criteria-suggestion-1", [first, second], Guid.NewGuid);

        run.Suggestions.Select(s => (s.Place, s.Text, s.Type, s.VerifiabilityNote, s.PostingPassage)).ShouldBe(
        [
            (1, "  5+ years of C#  ", CriterionType.Required, " CV \n experience ", "five years of C#"),
            (2, "PostgreSQL in production", CriterionType.Preferred, "Interview", "PostgreSQL in production"),
        ]);
        (run.SetAsideCount, run.PositionId, run.TenantId, run.RequestedByUserId, run.RequestedAt, run.Model, run.EngineVersion)
            .ShouldBe((0, position.Id, position.TenantId, requestedBy, Now, "claude-opus-5-5", "1.4.0/criteria-suggestion-1"));
        run.Suggestions.ShouldAllBe(s => s.RunId == run.Id && s.TenantId == position.TenantId);
    }

    public static TheoryData<string, SuggestedCriterion> Broken => new()
    {
        { "passage empty", Valid(passage: "") },
        { "passage spaces only", Valid(passage: "  \n ") },
        { "passage not in the posting", Valid(passage: "ten years of C#") },
        { "passage other letter case", Valid(passage: "Five years of C#") },
        { "passage over 500", Valid(passage: new string('x', 501)) },
        { "text empty", Valid(text: "") },
        { "text spaces only", Valid(text: "   ") },
        { "text over 200", Valid(text: new string('t', 201)) },
        { "text over 200 code points", Valid(text: string.Concat(Enumerable.Repeat("👍", 201))) },
        { "text with a line break", Valid(text: "5+ years\nof C#") },
        { "text with a carriage return", Valid(text: "5+ years\rof C#") },
        { "text with a line separator", Valid(text: "5+ years" + (char)0x2028 + "of C#") },
        { "note empty", Valid(note: "") },
        { "note spaces only", Valid(note: " \t ") },
        { "note over 500", Valid(note: new string('n', 501)) },
        { "type not a defined value", Valid(type: (CriterionType)7) },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void AC3_a_suggestion_breaking_a_rule_is_set_aside_and_counted_never_shown_or_repaired(string rule, SuggestedCriterion broken)
    {
        CriteriaSuggestionRun run = Run(Valid("English", "English is a plus.", "Interview"), broken, Valid("C#"));

        run.Suggestions.Select(s => s.Text).ShouldBe(["English", "C#"], rule);
        run.Suggestions.Select(s => s.Place).ShouldBe([1, 2], "places have no gap where one was set aside");
        run.SetAsideCount.ShouldBe(1, rule);
    }

    [Fact]
    public void AC3_a_passage_of_500_a_text_of_200_and_a_note_of_500_characters_are_kept()
    {
        string passage = new('p', 500);
        string text = string.Concat(Enumerable.Repeat("ç", 200));
        string note = new('n', 500);

        CriteriaSuggestionRun run = Run(Draft("Intro " + passage + " outro"), Valid(text, passage, note));

        run.Suggestions.ShouldHaveSingleItem().Text.ShouldBe(text);
        run.SetAsideCount.ShouldBe(0);
    }

    [Fact]
    public void AC3_a_text_of_200_code_points_beyond_200_UTF16_units_is_kept_as_the_database_counts_it()
    {
        string text = string.Concat(Enumerable.Repeat("👍", 200));
        text.Length.ShouldBe(400);

        Run(Valid(text)).Suggestions.ShouldHaveSingleItem();
    }

    [Fact]
    public void AC3_a_passage_quoted_across_a_line_break_with_other_spacing_is_kept()
    {
        CriteriaSuggestionRun run = Run(Valid(passage: "C#. PostgreSQL  in production."));

        run.Suggestions.ShouldHaveSingleItem().PostingPassage.ShouldBe("C#. PostgreSQL  in production.", "kept as quoted, not normalized");
    }

    [Fact]
    public void AC3_a_text_repeating_a_kept_one_ignoring_case_and_surrounding_spaces_is_set_aside()
    {
        CriteriaSuggestionRun run = Run(Valid("5+ years of C#"), Valid("  5+ YEARS OF c#  ", note: "Interview"), Valid("PostgreSQL", "PostgreSQL in production"));

        run.Suggestions.Select(s => s.Text).ShouldBe(["5+ years of C#", "PostgreSQL"]);
        run.SetAsideCount.ShouldBe(1);
    }

    [Fact]
    public void AC3_a_text_repeating_only_a_set_aside_one_is_kept()
    {
        CriteriaSuggestionRun run = Run(Valid("5+ years of C#", passage: "not in the posting"), Valid("5+ years of C#"));

        run.Suggestions.ShouldHaveSingleItem().Place.ShouldBe(1);
        run.SetAsideCount.ShouldBe(1);
    }

    [Fact]
    public void AC3_of_31_valid_suggestions_the_first_30_are_kept_and_one_is_counted()
    {
        SuggestedCriterion[] answer = [.. Enumerable.Range(1, 31).Select(i => Valid($"Criterion {i}"))];

        CriteriaSuggestionRun run = Run(answer);

        run.Suggestions.Select(s => s.Text).ShouldBe(Enumerable.Range(1, 30).Select(i => $"Criterion {i}"));
        run.Suggestions.Select(s => s.Place).ShouldBe(Enumerable.Range(1, 30));
        run.SetAsideCount.ShouldBe(1);
    }

    [Fact]
    public void AC3_an_answer_of_no_suggestions_is_valid_and_empty()
    {
        CriteriaSuggestionRun run = Run();

        run.Suggestions.ShouldBeEmpty();
        run.SetAsideCount.ShouldBe(0);
    }

    [Fact]
    public void S0014_the_text_forms_name_no_engine_content()
    {
        CriteriaSuggestionRun run = Run(Valid("Secret criterion text", note: "Secret note"));

        string[] texts = [run.ToString(), run.Suggestions[0].ToString()!, Valid("Secret criterion text").ToString()];

        texts.ShouldAllBe(t => !t.Contains("Secret", StringComparison.Ordinal) && !t.Contains("five years", StringComparison.Ordinal));
    }

    [Fact]
    public void AC4_an_edit_counts_as_a_change_only_when_text_type_or_note_differ_after_trimming()
    {
        CriterionSuggestion suggestion = Run(Valid(" 5+ years of C# ", note: "CV ")).Suggestions.Single();

        suggestion.DiffersFrom("5+ years of C#", CriterionType.Required, "  CV").ShouldBeFalse();
        suggestion.DiffersFrom("5+ years of c#", CriterionType.Required, "CV").ShouldBeTrue("letter case is a change");
        suggestion.DiffersFrom("5+ years of C#", CriterionType.Preferred, "CV").ShouldBeTrue();
        suggestion.DiffersFrom("5+ years of C#", CriterionType.Required, "CV, interview").ShouldBeTrue();
    }

    [Fact]
    public void AC4_decisions_name_the_suggestion_the_actor_the_kind_and_only_an_acceptance_a_criterion()
    {
        CriterionSuggestion suggestion = Run(Valid()).Suggestions.Single();
        Guid actor = Guid.NewGuid();
        Guid criterion = Guid.NewGuid();

        SuggestionDecision accepted = SuggestionDecision.Accept(suggestion, actor, Now, criterion, changed: false);
        SuggestionDecision changed = SuggestionDecision.Accept(suggestion, actor, Now, criterion, changed: true);
        SuggestionDecision dismissed = SuggestionDecision.Dismiss(suggestion, actor, Now);

        (accepted.SuggestionId, accepted.TenantId, accepted.Kind, accepted.ActorUserId, accepted.DecidedAt, accepted.CriterionId)
            .ShouldBe((suggestion.Id, suggestion.TenantId, SuggestionDecisionKind.Accepted, actor, Now, (Guid?)criterion));
        changed.Kind.ShouldBe(SuggestionDecisionKind.AcceptedWithChanges);
        (dismissed.Kind, dismissed.CriterionId).ShouldBe((SuggestionDecisionKind.Dismissed, (Guid?)null));
    }

    [Theory]
    [InlineData(PositionStatus.Open, "posting", 0, SuggestionRefusal.NotDraft)]
    [InlineData(PositionStatus.Closed, "posting", 0, SuggestionRefusal.NotDraft)]
    [InlineData(PositionStatus.Draft, "", 0, SuggestionRefusal.PostingEmpty)]
    [InlineData(PositionStatus.Draft, "  \n ", 0, SuggestionRefusal.PostingEmpty)]
    [InlineData(PositionStatus.Draft, "posting", 30, SuggestionRefusal.Limit)]
    public void AC1_asking_is_refused_on_an_open_or_closed_position_an_empty_posting_or_at_30_criteria(PositionStatus status, string posting, int criteria, SuggestionRefusal refusal)
    {
        Position position = Draft(posting);
        for (int i = 0; i < criteria; i++)
        {
            position.AddCriterion(Guid.NewGuid(), $"C{i}", CriterionType.Required, "CV", Now);
        }

        if (status != PositionStatus.Draft)
        {
            position.Open(Now);
            if (status == PositionStatus.Closed)
            {
                position.Close(Now);
            }
        }

        position.SuggestionRefusal.ShouldBe(refusal);
    }

    [Fact]
    public void AC1_asking_is_allowed_on_a_draft_with_a_posting_and_29_criteria()
    {
        Position position = Draft();
        for (int i = 0; i < 29; i++)
        {
            position.AddCriterion(Guid.NewGuid(), $"C{i}", CriterionType.Required, "CV", Now);
        }

        position.SuggestionRefusal.ShouldBeNull();
    }

    [Fact]
    public void AC4_a_criterion_added_from_a_suggestion_names_it_and_passes_the_same_rules()
    {
        Position position = Draft();
        Guid suggestion = Guid.NewGuid();

        position.AddCriterion(Guid.NewGuid(), "5+ years of C#", CriterionType.Required, "CV", Now, suggestion);

        Criterion added = position.Criteria.ShouldHaveSingleItem();
        (added.SuggestionId, added.FromSuggestion).ShouldBe(((Guid?)suggestion, true));
        Should.Throw<CriteriaChangeRefusedException>(() => position.AddCriterion(Guid.NewGuid(), "5+ YEARS OF C#", CriterionType.Required, "CV", Now, Guid.NewGuid()))
            .Reason.ShouldBe(CriteriaRefusal.Duplicate);
    }
}
