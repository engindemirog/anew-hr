using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Shouldly;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>
/// Spec 0020, AC-1 to AC-3 at the handler: a forward move records a reason of its target's list and an optional note;
/// the refusals that depend on the direction name their field (plan amendment A-3) and change nothing; a step back
/// keeps its written rationale and takes no reason.
/// </summary>
public sealed class MoveReasonCommandTests
{
    private const string Note = "Strong on the must-haves, a person wrote this.";

    internal static IEnumerable<(string Field, string Code)> Fields(ValidationException exception) =>
        exception.Errors.SelectMany(e => (e.Errors ?? []).Select(code => (e.Property!, code)));

    public static TheoryData<Role, ApplicationStage, MoveReason, bool> EveryRoleTargetReasonAndNote()
    {
        var data = new TheoryData<Role, ApplicationStage, MoveReason, bool>();
        foreach (Role role in new[] { Role.HrSpecialist, Role.HrManager })
        {
            foreach (ApplicationStage to in new[] { ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Outcome })
            {
                foreach (MoveReason reason in MoveReasons.For(to))
                {
                    data.Add(role, to, reason, true);
                    if (reason != MoveReason.Other)
                    {
                        data.Add(role, to, reason, false);
                    }
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryRoleTargetReasonAndNote))]
    public async Task S0020_AC1_HR_moves_forward_with_each_reason_of_the_target_with_and_without_a_note(Role role, ApplicationStage to, MoveReason reason, bool withNote)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        for (ApplicationStage next = ApplicationStage.Interview; next < to; next++)
        {
            await bed.MoveAsync(application, next);
        }

        bed.Actor = bed.As(role);
        bed.Time.Advance(TimeSpan.FromHours(1));
        int entries = bed.Log.Entries.Count;

        ApplicationView view = await bed.MoveWithAsync(application, to, reason.ToString(), withNote ? "  " + Note + "\n<b>as written</b> " : null);

        view.Stage.ShouldBe(to);
        (AuditLogEntry entry, AuditRationale? note) = bed.Log.Entries[^1];
        bed.Log.Entries.Count.ShouldBe(entries + 1);
        (entry.Action, entry.FromStage, entry.ToStage, entry.MoveReason, entry.BulkMoveId).ShouldBe((AuditAction.ApplicationMoved, (ApplicationStage?)(to - 1), (ApplicationStage?)to, (MoveReason?)reason, (Guid?)null));
        HistoryLineView line = view.History[^1];
        (line.Action, line.FromStage, line.ToStage, line.MoveReason, line.BatchSize, line.ActorName, line.At)
            .ShouldBe((ApplicationHistoryAction.Moved, (ApplicationStage?)(to - 1), to, (MoveReason?)reason, (int?)null, $"Staff {role}", bed.Time.GetUtcNow()));
        if (withNote)
        {
            note.ShouldNotBeNull().Text.ShouldBe(Note + "\n<b>as written</b>");
            line.Rationale.ShouldBe(Note + "\n<b>as written</b>");
        }
        else
        {
            note.ShouldBeNull();
            line.Rationale.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData(null, "reason", DecisionRules.ReasonRequired)]
    [InlineData("", "reason", DecisionRules.ReasonRequired)]
    [InlineData(nameof(MoveReason.OfferAccepted), "reason", DecisionRules.ReasonNotAllowed)]
    [InlineData(nameof(MoveReason.InterviewPositive), "reason", DecisionRules.ReasonNotAllowed)]
    public async Task S0020_AC2_a_forward_move_without_a_reason_of_its_target_s_list_is_refused_at_its_field_and_changes_nothing(string? reason, string field, string code)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        var before = PipelineTestBed.StateOf(application);

        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.MoveWithAsync(application, ApplicationStage.Interview, reason, Note));

        Fields(refused).ShouldBe([(field, code)]);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\t ")]
    public async Task S0020_AC2_Other_without_a_note_or_with_spaces_only_is_refused_at_the_note(string? note)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        var before = PipelineTestBed.StateOf(application);

        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.MoveWithAsync(application, ApplicationStage.Interview, nameof(MoveReason.Other), note));

        Fields(refused).ShouldBe([("rationale", DecisionRules.NoteRequired)]);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0020_AC2_a_note_of_spaces_only_with_a_preset_reason_is_no_note()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();

        ApplicationView view = await bed.MoveWithAsync(application, ApplicationStage.Interview, nameof(MoveReason.PointsToClarify), "   \n  ");

        view.Stage.ShouldBe(ApplicationStage.Interview);
        bed.Log.Entries.ShouldHaveSingleItem().Rationale.ShouldBeNull();
        view.History[^1].Rationale.ShouldBeNull();
    }

    [Fact]
    public async Task S0020_AC2_0011_s_refusals_still_come_first_archived_and_retention_ended_before_the_reason()
    {
        var bed = new PipelineTestBed();
        JobApplication archived = await bed.ApplyAsync();
        await bed.ArchiveAsync(archived);
        JobApplication ended = await bed.ApplyAsync(retentionEndsOn: bed.Today);
        bed.Time.Advance(TimeSpan.FromDays(1));

        (await Should.ThrowAsync<ConflictException>(() => bed.MoveWithAsync(archived, ApplicationStage.Interview, null, null))).Code.ShouldBe(ConflictException.ApplicationArchived);
        (await Should.ThrowAsync<ConflictException>(() => bed.MoveWithAsync(ended, ApplicationStage.Interview, null, null))).Code.ShouldBe(ConflictException.RetentionEnded);
        (await Should.ThrowAsync<ConflictException>(() => bed.MoveWithAsync(ended, ApplicationStage.Interview, null, null, version: 1))).Code.ShouldBe(ConflictException.ApplicationChanged);
        bed.Log.Entries.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(nameof(MoveReason.MeetsMustHaves))]
    [InlineData(nameof(MoveReason.InterviewPositive))]
    [InlineData(nameof(MoveReason.Other))]
    public async Task S0020_AC3_a_step_back_carrying_a_reason_is_refused_at_the_reason_and_changes_nothing(string reason)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        await bed.MoveAsync(application, ApplicationStage.Interview);
        await bed.MoveAsync(application, ApplicationStage.Offer);
        var before = PipelineTestBed.StateOf(application);

        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.MoveWithAsync(application, ApplicationStage.Interview, reason, PipelineTestBed.Rationale));

        Fields(refused).ShouldBe([("reason", DecisionRules.ReasonNotAllowed)]);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public async Task S0020_AC3_a_step_back_still_needs_its_written_rationale(string? rationale)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        await bed.MoveAsync(application, ApplicationStage.Interview);
        var before = PipelineTestBed.StateOf(application);

        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.MoveWithAsync(application, ApplicationStage.Screening, null, rationale));

        Fields(refused).ShouldBe([("rationale", "validation.required")]);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.Count.ShouldBe(1);

        ApplicationView back = await bed.MoveWithAsync(application, ApplicationStage.Screening, null, PipelineTestBed.Rationale);
        (back.History[^1].MoveReason, back.History[^1].Rationale).ShouldBe(((MoveReason?)null, PipelineTestBed.Rationale));
        bed.Log.Entries[^1].Entry.MoveReason.ShouldBeNull();
    }
}
