using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.InterviewKits.Commands.AcceptQuestion;
using AnewHr.Application.Features.InterviewKits.Commands.AddKitQuestion;
using AnewHr.Domain.CandidateEngine;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>Spec 0018, AC-6: accept, edit and accept, dismiss, add, remove; one append-only decision each; the 40-question limit.</summary>
public sealed class InterviewKitEditingTests
{
    private static async Task<KitTestBed> SuggestedAsync()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();
        return bed;
    }

    private static string Of(int length) => new string('q', length - 1) + "?";

    [Fact]
    public async Task AC6_accept_edit_and_accept_and_dismiss_each_append_one_decision_and_the_suggestion_is_unchanged()
    {
        KitTestBed bed = await SuggestedAsync();
        var (first, second, third) = (bed.NewestSuggestions[0], bed.NewestSuggestions[1], bed.NewestSuggestions[2]);
        byte[][] sealedBefore = [.. bed.Kits.Texts.Select(t => t.Sealed.ToArray())];

        await bed.Editing.AcceptAsync(first.Id, null, null, KitTestBed.Ct);
        await bed.Editing.AcceptAsync(second.Id, "How did you profile the slowest .NET endpoint?", "Names a profiler and a before/after number.", KitTestBed.Ct);
        await bed.Editing.DismissAsync(third.Id, KitTestBed.Ct);

        bed.Kits.Decisions.Select(d => (d.SuggestionId, d.Kind, d.KitQuestionId is not null)).ShouldBe(
        [
            (first.Id, InterviewQuestionDecisionKind.Accepted, true),
            (second.Id, InterviewQuestionDecisionKind.AcceptedWithChanges, true),
            (third.Id, InterviewQuestionDecisionKind.Dismissed, false),
        ]);
        bed.Kits.Questions.Select(q => (q.Question.Origin, q.Question.SuggestionId, q.Question.Question)).ShouldBe(
        [
            (KitQuestionOrigin.EngineAccepted, (Guid?)first.Id, "Which production C# services did you own, and for how long?"),
            (KitQuestionOrigin.EngineEdited, second.Id, "How did you profile the slowest .NET endpoint?"),
        ]);
        bed.Kits.Texts.Select(t => t.Sealed).ShouldBe(sealedBefore, "the engine's stored suggestion never changes");
        InterviewKitView view = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);
        view.KitCount.ShouldBe(2);
        view.Criteria.SelectMany(c => c.Suggestions).ShouldBeEmpty();
        view.Criteria[0].Questions.Select(q => q.AddedBy).ShouldBe(["Deniz Örnek", "Deniz Örnek"]);
    }

    [Fact]
    public async Task AC6_deciding_a_decided_or_replaced_suggestion_is_refused()
    {
        KitTestBed bed = await SuggestedAsync();
        Guid first = bed.NewestSuggestions[0].Id, second = bed.NewestSuggestions[1].Id;
        await bed.Editing.DismissAsync(first, KitTestBed.Ct);

        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AcceptAsync(first, null, null, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitDecided);

        await bed.SuggestAsync();
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.DismissAsync(second, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitReplaced);
        bed.Kits.Decisions.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC9_a_suggestion_whose_words_were_deleted_with_the_cv_is_changed_meanwhile()
    {
        KitTestBed bed = await SuggestedAsync();
        bed.Kits.DeleteTextsOf(bed.Match.CvId);

        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AcceptAsync(bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitChanged);
    }

    [Fact]
    public async Task AC6_HR_adds_an_own_question_to_a_not_met_criterion_without_a_listen_for_line_and_removes_a_kit_question()
    {
        KitTestBed bed = await SuggestedAsync();

        await bed.Editing.AddAsync(bed.ApplicationId, bed.Criteria[3].Id, "Which clusters did you upgrade yourself?", "  ", KitTestBed.Ct);
        Guid added = bed.Kits.Questions.Single().Question.Id;
        bed.Kits.Questions.Single().Question.ListenFor.ShouldBeNull();
        bed.Kits.Questions.Single().Question.Origin.ShouldBe(KitQuestionOrigin.Human);

        await bed.Editing.RemoveAsync(added, KitTestBed.Ct);

        bed.Kits.Questions.Count.ShouldBe(1, "kept on record");
        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).KitCount.ShouldBe(0);
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.RemoveAsync(added, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitChanged);
    }

    [Fact]
    public async Task AC6_the_41st_kit_question_is_refused()
    {
        KitTestBed bed = await SuggestedAsync();
        for (int i = 1; i <= 39; i++)
        {
            await bed.Editing.AddAsync(bed.ApplicationId, bed.Criteria[i % 4].Id, $"Own question number {i}?", null, KitTestBed.Ct);
        }

        await bed.Editing.AcceptAsync(bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct); // the 40th

        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AddAsync(bed.ApplicationId, bed.Criteria[0].Id, "One question too many?", null, KitTestBed.Ct)))
            .Code.ShouldBe(ConflictException.KitFull);
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AcceptAsync(bed.NewestSuggestions[1].Id, null, null, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitFull);
        bed.Kits.Questions.Count.ShouldBe(40);
    }

    [Fact]
    public async Task AC6_archived_or_retention_ended_records_nothing_and_another_position_s_criterion_is_not_found()
    {
        KitTestBed bed = await SuggestedAsync();
        await Should.ThrowAsync<NotFoundException>(() => bed.Editing.AddAsync(bed.ApplicationId, Guid.NewGuid(), "Which clusters did you run?", null, KitTestBed.Ct));

        bed.Match.Subject = bed.Match.Subject with { Archived = true };
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.DismissAsync(bed.NewestSuggestions[0].Id, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitArchived);

        bed.Match.Subject = bed.Match.Subject with { Archived = false, RetentionEndsOn = bed.Today.AddDays(-1) };
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AddAsync(bed.ApplicationId, bed.Criteria[0].Id, "Which clusters did you run?", null, KitTestBed.Ct)))
            .Code.ShouldBe(ConflictException.KitRetentionEnded);
        bed.Kits.Decisions.ShouldBeEmpty();
        bed.Kits.Questions.ShouldBeEmpty();
    }

    [Fact]
    public async Task L3_an_archive_or_retention_end_committed_while_waiting_for_the_lock_is_refused()
    {
        // Review round 1 L-3: the subject is read after the application lock is granted, so its state is the committed one.
        KitTestBed bed = await SuggestedAsync();
        Guid added = await AddOneAsync(bed);
        bed.Kits.OnLock = () => bed.Match.Subject = bed.Match.Subject with { Archived = true };

        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AcceptAsync(bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitArchived);
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.DismissAsync(bed.NewestSuggestions[0].Id, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitArchived);
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AddAsync(bed.ApplicationId, bed.Criteria[0].Id, "Which clusters did you run?", null, KitTestBed.Ct)))
            .Code.ShouldBe(ConflictException.KitArchived);
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.RemoveAsync(added, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitArchived);

        bed.Kits.OnLock = () => bed.Match.Subject = bed.Match.Subject with { Archived = false, RetentionEndsOn = bed.Today.AddDays(-1) };
        (await Should.ThrowAsync<ConflictException>(() => bed.Editing.AddAsync(bed.ApplicationId, bed.Criteria[0].Id, "Which clusters did you run?", null, KitTestBed.Ct)))
            .Code.ShouldBe(ConflictException.KitRetentionEnded);
        bed.Kits.Decisions.ShouldBeEmpty();
        bed.Kits.Questions.Count.ShouldBe(1);
        bed.Kits.Removals.ShouldBeEmpty();
    }

    private static async Task<Guid> AddOneAsync(KitTestBed bed)
    {
        await bed.Editing.AddAsync(bed.ApplicationId, bed.Criteria[3].Id, "Which clusters did you upgrade yourself?", null, KitTestBed.Ct);
        return bed.Kits.Questions.ShouldHaveSingleItem().Question.Id;
    }

    [Theory]
    [InlineData(10, 10, true)]
    [InlineData(500, 300, true)]
    [InlineData(9, 10, false)]
    [InlineData(501, 10, false)]
    [InlineData(10, 9, false)]
    [InlineData(10, 301, false)]
    public void AC6_edit_and_accept_lengths(int question, int listenFor, bool valid)
    {
        ValidationResult result = new AcceptQuestionCommandValidator().Validate(new AcceptQuestionCommand(Guid.NewGuid(), Of(question), Of(listenFor)));
        result.IsValid.ShouldBe(valid);
    }

    [Fact]
    public void AC6_a_line_break_is_refused_and_an_acceptance_without_texts_is_valid()
    {
        new AcceptQuestionCommandValidator().Validate(new AcceptQuestionCommand(Guid.NewGuid(), "How did you\nlead the team?", "Names a team size.")).Errors
            .Select(e => e.ErrorMessage).ShouldBe([KitTextRules.LineBreak]);
        new AcceptQuestionCommandValidator().Validate(new AcceptQuestionCommand(Guid.NewGuid(), null, null)).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("Names a team size.", true)]
    [InlineData("Too short", false)]
    public void AC6_an_own_question_s_listen_for_line_is_optional(string? listenFor, bool valid)
    {
        new AddKitQuestionCommandValidator().Validate(new AddKitQuestionCommand(Guid.NewGuid(), Guid.NewGuid(), "Which clusters did you run?", listenFor)).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void AC6_an_own_question_needs_a_criterion()
    {
        new AddKitQuestionCommandValidator().Validate(new AddKitQuestionCommand(Guid.NewGuid(), null, "Which clusters did you run?", null)).Errors
            .Select(e => e.ErrorMessage).ShouldBe([KitTextRules.CriterionRequired]);
    }
}
