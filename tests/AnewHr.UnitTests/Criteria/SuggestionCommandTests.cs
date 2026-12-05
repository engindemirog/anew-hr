using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Criteria.Suggestions;
using AnewHr.Application.Features.Criteria.Suggestions.Commands.AcceptSuggestion;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Positions;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.Criteria;

/// <summary>
/// Spec 0014 at the converter's handlers (the in-memory store and a scripted engine; no provider): refusals come before
/// any engine call, an unavailable engine stores nothing, the answer is stored in a transaction of its own after the call
/// (B-85), and each suggestion is decided once, from the newest answer only, with one decision record.
/// </summary>
public sealed class SuggestionCommandTests
{
    private const string Posting = "We need five years of C#. English is required. React is a plus.";

    private static CancellationToken Ct => PositionTestBed.Ct;

    private static CriteriaSuggestionAnswerItem Item(string text, string passage, SuggestedCriterionType type = SuggestedCriterionType.Required, string note = "Interview") =>
        new(text, type, note, passage);

    private static CriteriaSuggestionAnswer Typical => new(
    [
        Item("5+ years of C#", "We need five years of C#."),
        Item("English", "English is required."),
        Item("React", "React is a plus.", SuggestedCriterionType.Preferred, "Portfolio"),
    ]);

    private static (PositionTestBed Bed, Position Position, ScriptedEngine Engine, CriteriaSuggestionManagement Converter) Draft(string posting = Posting)
    {
        var bed = new PositionTestBed();
        Position position = bed.Seed(postingText: posting);
        var engine = new ScriptedEngine(bed.Store);
        return (bed, position, engine, bed.Suggestions(engine));
    }

    [Fact]
    public async Task S0014_AC1_suggestions_are_stored_in_the_engine_s_order_with_model_and_time_and_nothing_becomes_a_criterion()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);

        CriteriaSuggestionsView view = await converter.SuggestAsync(position.Id, Ct);

        SuggestionRunView latest = view.Latest.ShouldNotBeNull();
        latest.Pending.Select(s => s.Text).ShouldBe(["5+ years of C#", "English", "React"]);
        latest.Pending[2].ShouldBe(new SuggestionView(latest.Pending[2].Id, "React", CriterionType.Preferred, "Portfolio", "React is a plus."));
        (latest.Model, latest.RequestedAt, latest.SetAsideCount).ShouldBe(("claude-opus-5-5", PositionTestBed.Start, 0));
        position.Criteria.ShouldBeEmpty();
        bed.Store.CriterionRecords.ShouldBeEmpty();
        bed.Store.SuggestionRuns.Single().RequestedByUserId.ShouldBe(bed.Specialist.Id);
    }

    [Fact]
    public async Task S0014_AC2_the_engine_reads_the_stored_posting_text_and_nothing_else()
    {
        var (_, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);

        await converter.SuggestAsync(position.Id, Ct);

        PromptText given = engine.Inputs.Single().ShouldBeOfType<CriteriaSuggestionInput>().PostingText;
        (given.Source, given.Text).ShouldBe((PromptTextSource.PostingText, Posting));
        engine.Tasks.Single().ShouldBeSameAs(CriteriaSuggestionTasks.SuggestFromPosting);
    }

    [Fact]
    public async Task S0014_AC9_B85_the_engine_is_called_outside_any_transaction_with_nothing_pending_and_the_answer_stored_after()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);

        await converter.SuggestAsync(position.Id, Ct);

        engine.SawOpenTransaction.ShouldBe([false]);
        engine.SawPendingChanges.ShouldBe([false]);
        bed.Store.Calls.ShouldBe([$"find:{position.Id}", $"lock-status:{position.Id}", "save"]);
        bed.Store.Transactions.ShouldBe(1);
    }

    [Theory]
    [InlineData("closed", ConflictException.PositionNotDraft)]
    [InlineData("open", ConflictException.PositionNotDraft)]
    [InlineData("blank", ConflictException.SuggestionPostingEmpty)]
    [InlineData("thirty", ConflictException.CriteriaLimit)]
    public async Task S0014_AC1_a_refused_request_names_its_reason_and_never_reaches_the_engine(string state, string code)
    {
        var bed = new PositionTestBed();
        Position position = state switch
        {
            "closed" => bed.Seed(PositionStatus.Closed),
            "open" => bed.Seed(PositionStatus.Open),
            "blank" => bed.Seed(postingText: "  \n "),
            _ => bed.Seed(),
        };
        if (state == "thirty")
        {
            for (int i = 0; i < Position.MaxCriteria; i++)
            {
                position.AddCriterion(Guid.NewGuid(), $"Criterion {i}", CriterionType.Required, "CV", PositionTestBed.Start);
            }
        }

        var engine = new ScriptedEngine(bed.Store);

        (await Should.ThrowAsync<ConflictException>(() => bed.Suggestions(engine).SuggestAsync(position.Id, Ct))).Code.ShouldBe(code);

        engine.Inputs.ShouldBeEmpty();
        bed.Store.SuggestionRuns.ShouldBeEmpty();
        bed.Store.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task S0014_AC8_another_organization_s_position_is_not_found_and_the_engine_is_not_called()
    {
        var (_, _, engine, converter) = Draft();

        await Should.ThrowAsync<NotFoundException>(() => converter.SuggestAsync(Guid.NewGuid(), Ct));

        engine.Inputs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(EngineUnavailableReason.NotConfigured)]
    [InlineData(EngineUnavailableReason.InvalidAnswer)]
    [InlineData(EngineUnavailableReason.TimeLimit)]
    public async Task S0014_AC7_an_unavailable_engine_gives_its_reason_and_stores_nothing(EngineUnavailableReason reason)
    {
        var (bed, position, engine, converter) = Draft();
        engine.Failures.Enqueue(reason);

        (await Should.ThrowAsync<EngineUnavailableException>(() => converter.SuggestAsync(position.Id, Ct))).Reason.ShouldBe(reason);

        bed.Store.SuggestionRuns.ShouldBeEmpty();
        bed.Store.Saves.ShouldBe(0);
        position.Criteria.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC7_an_earlier_list_stays_when_a_later_request_finds_the_engine_unavailable()
    {
        var (_, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        await converter.SuggestAsync(position.Id, Ct);
        engine.Failures.Enqueue(EngineUnavailableReason.Unreachable);

        await Should.ThrowAsync<EngineUnavailableException>(() => converter.SuggestAsync(position.Id, Ct));

        (await converter.ViewAsync(position.Id, Ct)).Latest.ShouldNotBeNull().Pending.Count.ShouldBe(3);
    }

    [Fact]
    public async Task S0014_AC6_a_position_opened_while_the_engine_worked_stores_nothing_and_answers_not_draft()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        bed.Store.OnSuggestionLock = _ => position.Open(PositionTestBed.Start);

        (await Should.ThrowAsync<ConflictException>(() => converter.SuggestAsync(position.Id, Ct))).Code.ShouldBe(ConflictException.PositionNotDraft);

        bed.Store.SuggestionRuns.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC3_an_answer_with_no_suggestions_is_stored_as_no_criteria_found()
    {
        var (_, position, engine, converter) = Draft();
        engine.Answers.Enqueue(new CriteriaSuggestionAnswer([]));

        SuggestionRunView latest = (await converter.SuggestAsync(position.Id, Ct)).Latest.ShouldNotBeNull();

        (latest.Pending.Count, latest.SetAsideCount).ShouldBe((0, 0));
    }

    [Fact]
    public async Task S0014_AC3_a_passage_not_in_the_posting_is_set_aside_and_counted()
    {
        var (_, position, engine, converter) = Draft();
        engine.Answers.Enqueue(new CriteriaSuggestionAnswer([Item("C#", "We need five years of C#."), Item("Go", "We need Go.")]));

        SuggestionRunView latest = (await converter.SuggestAsync(position.Id, Ct)).Latest.ShouldNotBeNull();

        latest.Pending.Select(s => s.Text).ShouldBe(["C#"]);
        latest.SetAsideCount.ShouldBe(1);
    }

    [Fact]
    public async Task S0014_AC4_accepting_as_suggested_adds_the_criterion_last_with_its_origin_the_0009_record_and_one_decision()
    {
        var (bed, position, engine, converter) = Draft();
        position.AddCriterion(Guid.NewGuid(), "Existing", CriterionType.Required, "CV", PositionTestBed.Start);
        engine.Answers.Enqueue(Typical);
        SuggestionView english = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[1];

        AcceptedSuggestion accepted = await converter.AcceptAsync(position.Id, english.Id, null, bed.VersionOf(position), Ct);

        accepted.Position.Criteria.Select(c => (c.Text, c.FromSuggestion)).ShouldBe([("Existing", false), ("English", true)]);
        position.Criteria[1].SuggestionId.ShouldBe(english.Id);
        bed.Store.CriterionRecords.Single().Kind.ShouldBe(CriterionChangeKind.Added);
        SuggestionDecision decision = bed.Store.Decisions.Single();
        (decision.Kind, decision.CriterionId, decision.ActorUserId).ShouldBe((SuggestionDecisionKind.Accepted, position.Criteria[1].Id, bed.Specialist.Id));
        accepted.Suggestions.Latest!.Pending.Select(s => s.Text).ShouldBe(["5+ years of C#", "React"]);
        accepted.Suggestions.Latest.Accepted.ShouldBe(1);
    }

    [Fact]
    public async Task S0014_AC4_edit_and_accept_keeps_the_person_s_words_and_records_accepted_with_changes_the_suggestion_keeps_the_engine_s()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        SuggestionView react = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[2];

        AcceptedSuggestion accepted = await converter.AcceptAsync(position.Id, react.Id, new CriterionEdit("React or Vue", CriterionType.Preferred, "Portfolio"), bed.VersionOf(position), Ct);

        accepted.Position.Criteria.Single().Text.ShouldBe("React or Vue");
        bed.Store.Decisions.Single().Kind.ShouldBe(SuggestionDecisionKind.AcceptedWithChanges);
        bed.Store.SuggestionRuns.Single().Suggestions[2].Text.ShouldBe("React");
        accepted.Suggestions.Latest!.AcceptedWithChanges.ShouldBe(1);
    }

    [Fact]
    public async Task S0014_AC4_an_edit_that_changes_nothing_after_trimming_is_a_plain_acceptance()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        SuggestionView react = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[2];

        await converter.AcceptAsync(position.Id, react.Id, new CriterionEdit("  React ", CriterionType.Preferred, "Portfolio  "), bed.VersionOf(position), Ct);

        bed.Store.Decisions.Single().Kind.ShouldBe(SuggestionDecisionKind.Accepted);
    }

    [Fact]
    public async Task S0014_AC4_accepting_follows_every_0009_rule_a_duplicate_is_refused_and_nothing_is_written()
    {
        var (bed, position, engine, converter) = Draft();
        position.AddCriterion(Guid.NewGuid(), "english", CriterionType.Required, "CV", PositionTestBed.Start);
        engine.Answers.Enqueue(Typical);
        SuggestionView english = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[1];

        (await Should.ThrowAsync<ConflictException>(() => converter.AcceptAsync(position.Id, english.Id, null, bed.VersionOf(position), Ct)))
            .Code.ShouldBe(ConflictException.CriterionDuplicate);

        bed.Store.Decisions.ShouldBeEmpty();
        bed.Store.CriterionRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC4_accepting_with_an_outdated_view_is_refused_as_changed()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        SuggestionView first = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[0];
        uint seen = bed.VersionOf(position);
        bed.Store.ChangeElsewhere(position);

        (await Should.ThrowAsync<ConflictException>(() => converter.AcceptAsync(position.Id, first.Id, null, seen, Ct))).Code.ShouldBe(ConflictException.PositionChanged);

        bed.Store.Decisions.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC5_dismissing_records_one_decision_and_takes_the_suggestion_off_the_list_with_no_criterion()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        SuggestionView first = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[0];

        CriteriaSuggestionsView view = await converter.DismissAsync(position.Id, first.Id, Ct);

        view.Latest!.Pending.Select(s => s.Text).ShouldBe(["English", "React"]);
        view.Latest.Dismissed.ShouldBe(1);
        SuggestionDecision decision = bed.Store.Decisions.Single();
        (decision.Kind, decision.CriterionId).ShouldBe((SuggestionDecisionKind.Dismissed, (Guid?)null));
        position.Criteria.ShouldBeEmpty();
        bed.Store.CriterionRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC5_a_decided_suggestion_cannot_be_decided_again_either_way()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        SuggestionView first = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[0];
        await converter.DismissAsync(position.Id, first.Id, Ct);

        (await Should.ThrowAsync<ConflictException>(() => converter.DismissAsync(position.Id, first.Id, Ct))).Code.ShouldBe(ConflictException.SuggestionDecided);
        (await Should.ThrowAsync<ConflictException>(() => converter.AcceptAsync(position.Id, first.Id, null, bed.VersionOf(position), Ct))).Code.ShouldBe(ConflictException.SuggestionDecided);

        bed.Store.Decisions.Count.ShouldBe(1);
        position.Criteria.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC6_a_newer_answer_replaces_the_undecided_suggestions_of_the_older_one()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        engine.Answers.Enqueue(new CriteriaSuggestionAnswer([Item("English", "English is required.")]));
        SuggestionView old = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[0];
        CriteriaSuggestionsView newer = await converter.SuggestAsync(position.Id, Ct);

        newer.Latest!.Pending.Select(s => s.Text).ShouldBe(["English"]);
        (await Should.ThrowAsync<ConflictException>(() => converter.AcceptAsync(position.Id, old.Id, null, bed.VersionOf(position), Ct))).Code.ShouldBe(ConflictException.SuggestionReplaced);
        (await Should.ThrowAsync<ConflictException>(() => converter.DismissAsync(position.Id, old.Id, Ct))).Code.ShouldBe(ConflictException.SuggestionReplaced);
        bed.Store.Decisions.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC6_once_the_position_is_open_no_suggestion_can_be_decided()
    {
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(Typical);
        SuggestionView first = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[0];
        position.Open(PositionTestBed.Start);

        (await Should.ThrowAsync<ConflictException>(() => converter.DismissAsync(position.Id, first.Id, Ct))).Code.ShouldBe(ConflictException.PositionNotDraft);
        (await Should.ThrowAsync<ConflictException>(() => converter.AcceptAsync(position.Id, first.Id, null, bed.VersionOf(position), Ct))).Code.ShouldBe(ConflictException.PositionNotDraft);
    }

    [Fact]
    public async Task S0014_AC8_a_suggestion_of_another_position_is_not_found()
    {
        var (bed, position, engine, converter) = Draft();
        Position other = bed.Seed(postingText: Posting);
        engine.Answers.Enqueue(Typical);
        SuggestionView first = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending[0];

        await Should.ThrowAsync<NotFoundException>(() => converter.DismissAsync(other.Id, first.Id, Ct));
        await Should.ThrowAsync<NotFoundException>(() => converter.AcceptAsync(other.Id, first.Id, null, bed.VersionOf(other), Ct));
    }

    [Fact]
    public async Task S0014_AC1_a_position_nobody_asked_for_has_no_latest_answer()
    {
        var (_, position, _, converter) = Draft();

        (await converter.ViewAsync(position.Id, Ct)).Latest.ShouldBeNull();
    }

    [Fact]
    public void S0014_the_accept_command_checks_edited_fields_with_0009_s_rules_and_none_when_accepted_as_suggested()
    {
        var validator = new AcceptSuggestionCommandValidator();

        validator.Validate(new AcceptSuggestionCommand(Guid.NewGuid(), Guid.NewGuid(), null, null, null, 1)).IsValid.ShouldBeTrue();
        validator.Validate(new AcceptSuggestionCommand(Guid.NewGuid(), Guid.NewGuid(), "Text", "Required", "Note", 1)).IsValid.ShouldBeTrue();
        validator.Validate(new AcceptSuggestionCommand(Guid.NewGuid(), Guid.NewGuid(), "Text", null, null, 1)).Errors.Select(e => (e.PropertyName, e.ErrorMessage))
            .ShouldBe([("Type", "validation.required"), ("Note", "validation.required")], ignoreOrder: true);
        validator.Validate(new AcceptSuggestionCommand(Guid.NewGuid(), Guid.NewGuid(), new string('x', 201), "required", "Note", 1)).Errors.Select(e => e.ErrorMessage)
            .ShouldBe(["validation.too-long", "criteria.type-invalid"], ignoreOrder: true);
    }

    /// <summary>
    /// Review round 1, L-5: a suggestion of 200 astral characters is kept by the domain (code points), so Edit and
    /// accept with the same words must not refuse it as too long — both count characters.
    /// </summary>
    [Fact]
    public async Task S0014_L5_accept_and_edit_and_accept_agree_on_a_text_of_200_astral_characters()
    {
        string text200 = string.Concat(Enumerable.Repeat("😀", 200));
        string note500 = string.Concat(Enumerable.Repeat("𝒩", 500));
        var (bed, position, engine, converter) = Draft();
        engine.Answers.Enqueue(new CriteriaSuggestionAnswer([new CriteriaSuggestionAnswerItem(text200, SuggestedCriterionType.Required, note500, "five years of C#")]));
        SuggestionView kept = (await converter.SuggestAsync(position.Id, Ct)).Latest!.Pending.ShouldHaveSingleItem("the domain keeps 200 code points");

        new AcceptSuggestionCommandValidator().Validate(new AcceptSuggestionCommand(position.Id, kept.Id, text200, "Preferred", note500, bed.VersionOf(position)))
            .IsValid.ShouldBeTrue("Edit and accept takes what Accept takes");
        new AcceptSuggestionCommandValidator().Validate(new AcceptSuggestionCommand(position.Id, kept.Id, text200 + "😀", "Preferred", note500, bed.VersionOf(position)))
            .Errors.Select(e => e.ErrorMessage).ShouldBe(["validation.too-long"]);
    }

    [Fact]
    public void S0014_requests_and_views_never_print_the_person_s_or_the_engine_s_words()
    {
        new AcceptSuggestionCommand(Guid.NewGuid(), Guid.NewGuid(), "Secret text", "Required", "Secret note", 1).ToString().ShouldNotContain("Secret");
        new SuggestionView(Guid.NewGuid(), "Secret text", CriterionType.Required, "Secret note", "Secret passage").ToString().ShouldNotContain("Secret");
        new CriterionEdit("Secret text", CriterionType.Required, "Secret note").ToString().ShouldNotContain("Secret");
    }

    /// <summary>An engine that answers from a script and notes how it was called; it never reaches a provider.</summary>
    private sealed class ScriptedEngine(InMemoryPositionStore store) : IEngineGateway
    {
        public Queue<CriteriaSuggestionAnswer> Answers { get; } = new();

        public Queue<EngineUnavailableReason> Failures { get; } = new();

        public List<object> Inputs { get; } = [];

        public List<object> Tasks { get; } = [];

        public List<bool> SawOpenTransaction { get; } = [];

        public List<bool> SawPendingChanges { get; } = [];

        public Task<EngineResult<TOutput>> RunAsync<TInput, TOutput>(EngineTask<TInput, TOutput> task, TInput input, CancellationToken cancellationToken)
            where TInput : IPromptInput
            where TOutput : class
        {
            Inputs.Add(input);
            Tasks.Add(task);
            SawOpenTransaction.Add(store.HasOpenTransaction);
            SawPendingChanges.Add(store.HasPendingChanges);
            return Task.FromResult(Failures.TryDequeue(out EngineUnavailableReason reason)
                ? EngineResult<TOutput>.EngineUnavailable(reason)
                : EngineResult<TOutput>.Answered((TOutput)(object)Answers.Dequeue(), "claude-opus-5-5", "1.4.0+0123abc/criteria-suggestion-1"));
        }
    }
}
