using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplications;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using FluentValidation.Results;
using Shouldly;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>
/// Spec 0020, AC-4 and AC-5 at the handler and the validator: a bulk move moves every ticked application one step
/// forward with one reason, oldest first, one entry each with one shared bulk reference and its own copy of the note;
/// any refused application refuses the whole batch, lists every refusal and writes nothing.
/// </summary>
public sealed class MoveApplicationsCommandTests
{
    private const string Note = "Moved together after the screening call.";

    private static async Task<List<JobApplication>> InStageAsync(PipelineTestBed bed, ApplicationStage stage, int count)
    {
        List<JobApplication> applications = [];
        for (int i = 0; i < count; i++)
        {
            JobApplication application = await bed.ApplyAsync();
            for (ApplicationStage next = ApplicationStage.Interview; next <= stage; next++)
            {
                await bed.MoveAsync(application, next);
            }

            applications.Add(application);
        }

        return applications;
    }

    private static Task<BulkMoveView> MoveSeveralAsync(PipelineTestBed bed, ApplicationStage from, IEnumerable<JobApplication> applications, MoveReason reason, string? note = null, Guid? positionId = null) =>
        new MoveApplicationsCommandHandler(bed.Decisions).Handle(
            new MoveApplicationsCommand(positionId ?? bed.Position.Id, from.ToString(), [.. applications.Select(a => new BulkMoveItem(a.Id, bed.VersionOf(a)))], reason.ToString(), note),
            PipelineTestBed.Ct);

    [Theory]
    [InlineData(ApplicationStage.Screening, MoveReason.MeetsMustHaves, Role.HrSpecialist)]
    [InlineData(ApplicationStage.Interview, MoveReason.ReferencesChecked, Role.HrManager)]
    [InlineData(ApplicationStage.Offer, MoveReason.Other, Role.HrSpecialist)]
    public async Task S0020_AC4_HR_moves_several_of_one_column_one_step_forward_with_one_reason_and_a_note(ApplicationStage from, MoveReason reason, Role role)
    {
        var bed = new PipelineTestBed();
        List<JobApplication> applications = await InStageAsync(bed, from, 4);
        JobApplication unticked = applications[1];
        JobApplication[] ticked = [applications[3], applications[0], applications[2]];
        var untickedBefore = PipelineTestBed.StateOf(unticked);
        int entries = bed.Log.Entries.Count;
        bed.Actor = bed.As(role);
        bed.Time.Advance(TimeSpan.FromHours(1));

        BulkMoveView moved = await MoveSeveralAsync(bed, from, ticked, reason, Note);

        moved.ShouldBe(new BulkMoveView(3, from + 1));
        ticked.ShouldAllBe(a => a.Stage == from + 1 && a.StageChangedAt == bed.Time.GetUtcNow());
        PipelineTestBed.StateOf(unticked).ShouldBe(untickedBefore);
        var written = bed.Log.Entries.Skip(entries).ToList();
        written.Select(e => e.Entry.ApplicationId).ShouldBe([applications[0].Id, applications[2].Id, applications[3].Id]);
        // EF Core inserts one table's rows in key order: the ids ascend along the oldest-first order (integration: the sequence).
        written.Select(e => e.Entry.Id).ShouldBe(written.Select(e => e.Entry.Id).Order());
        written.ShouldAllBe(e => e.Entry.MoveReason == reason && e.Entry.FromStage == from && e.Entry.ToStage == from + 1 && e.Entry.ActorUserId == bed.Actor.UserId);
        written.Select(e => e.Entry.BulkMoveId).Distinct().ShouldHaveSingleItem().ShouldNotBeNull();
        written.Select(e => e.Rationale.ShouldNotBeNull()).ShouldAllBe(r => r.Text == Note);
        written.Select(e => e.Rationale!.AuditEntryId).ShouldBe(written.Select(e => e.Entry.Id));
        HistoryLineView line = (await bed.GetAsync(ticked[0].Id)).History[^1];
        (line.MoveReason, line.BatchSize, line.Rationale, line.FromStage, line.ToStage).ShouldBe(((MoveReason?)reason, (int?)3, Note, (ApplicationStage?)from, from + 1));
    }

    [Fact]
    public async Task S0020_AC4_one_application_and_no_note_writes_one_entry_and_no_note_row_and_locks_in_id_order_first()
    {
        var bed = new PipelineTestBed();
        List<JobApplication> applications = await InStageAsync(bed, ApplicationStage.Screening, 3);
        bed.Log.Calls.Clear();

        (await MoveSeveralAsync(bed, ApplicationStage.Screening, [applications[0]], MoveReason.PointsToClarify)).Moved.ShouldBe(1);

        (AuditLogEntry entry, AuditRationale? note) = bed.Log.Entries.ShouldHaveSingleItem();
        (entry.MoveReason, note).ShouldBe(((MoveReason?)MoveReason.PointsToClarify, (AuditRationale?)null));
        (await bed.GetAsync(applications[0].Id)).History[^1].BatchSize.ShouldBe(1);

        bed.Log.Calls.Clear();
        await MoveSeveralAsync(bed, ApplicationStage.Screening, [applications[2], applications[1]], MoveReason.MeetsMustHaves, "   ");
        bed.Log.Calls[0].ShouldBe($"lock-many:{string.Join(',', new[] { applications[1].Id, applications[2].Id }.Order())}");
        bed.Log.Entries.Skip(1).ShouldAllBe(e => e.Rationale == null);
    }

    [Fact]
    public async Task S0020_AC4_fifty_applications_move_in_one_batch()
    {
        var bed = new PipelineTestBed();
        List<JobApplication> applications = await InStageAsync(bed, ApplicationStage.Screening, 50);

        (await MoveSeveralAsync(bed, ApplicationStage.Screening, applications, MoveReason.MeetsMustHaves)).Moved.ShouldBe(50);

        bed.Log.Entries.Count.ShouldBe(50);
        bed.Log.Entries.Select(e => e.Entry.BulkMoveId).Distinct().Count().ShouldBe(1);
        (await bed.PipelineAsync(bed.Position.Id)).Applications.ShouldAllBe(a => a.Stage == ApplicationStage.Interview);
    }

    [Fact]
    public async Task S0020_AC5_any_refused_application_refuses_the_whole_batch_lists_every_refusal_and_writes_nothing()
    {
        var bed = new PipelineTestBed();
        List<JobApplication> fine = await InStageAsync(bed, ApplicationStage.Screening, 2);
        JobApplication archived = (await InStageAsync(bed, ApplicationStage.Screening, 1))[0];
        await bed.ArchiveAsync(archived);
        JobApplication interview = (await InStageAsync(bed, ApplicationStage.Interview, 1))[0];
        JobApplication ended = await bed.ApplyAsync(retentionEndsOn: bed.Today);
        JobApplication today = await bed.ApplyAsync(retentionEndsOn: bed.Today.AddDays(1));
        JobApplication stale = (await InStageAsync(bed, ApplicationStage.Screening, 1))[0];
        Position other = bed.Candidates.Positions.Seed(PositionStatus.Open);
        JobApplication foreign = await bed.ApplyAsync(other);
        bed.Time.Advance(TimeSpan.FromDays(1));
        string BusinessId(JobApplication a) => bed.Candidates.Store.Candidates.Single(c => c.Id == a.CandidateId).BusinessId;
        Guid unknown = Guid.NewGuid();
        int entries = bed.Log.Entries.Count;
        var states = new[] { fine[0], fine[1], archived, interview, ended, today, stale, foreign }.Select(a => (a.Id, PipelineTestBed.StateOf(a))).ToList();
        BulkMoveItem[] items =
        [
            new(fine[0].Id, bed.VersionOf(fine[0])), new(archived.Id, bed.VersionOf(archived)), new(interview.Id, bed.VersionOf(interview)),
            new(ended.Id, bed.VersionOf(ended)), new(today.Id, bed.VersionOf(today)), new(stale.Id, bed.VersionOf(stale) - 1), new(foreign.Id, bed.VersionOf(foreign)),
            new(unknown, 7), new(fine[1].Id, bed.VersionOf(fine[1])),
        ];

        BulkMoveRefusedException refused = await Should.ThrowAsync<BulkMoveRefusedException>(() =>
            new MoveApplicationsCommandHandler(bed.Decisions).Handle(new MoveApplicationsCommand(bed.Position.Id, "Screening", items, nameof(MoveReason.MeetsMustHaves), Note), PipelineTestBed.Ct));

        refused.Refused.ShouldBe(
        [
            new BulkMoveRefusal(archived.Id, BusinessId(archived), ConflictException.ApplicationArchived),
            new BulkMoveRefusal(interview.Id, BusinessId(interview), PipelineDecisions.NotInStageCode),
            new BulkMoveRefusal(ended.Id, BusinessId(ended), ConflictException.RetentionEnded),
            new BulkMoveRefusal(stale.Id, BusinessId(stale), ConflictException.ApplicationChanged),
            new BulkMoveRefusal(foreign.Id, BusinessId(foreign), PipelineDecisions.OtherPositionCode),
            new BulkMoveRefusal(unknown, null, PipelineDecisions.NotFoundCode),
        ]);
        foreach ((Guid id, var state) in states)
        {
            PipelineTestBed.StateOf(bed.Candidates.Store.Applications.Single(a => a.Id == id)).ShouldBe(state);
        }

        bed.Log.Entries.Count.ShouldBe(entries);
    }

    [Fact]
    public async Task S0020_AC5_a_Hiring_Manager_s_foreign_position_is_not_found_revealing_nothing()
    {
        var bed = new PipelineTestBed();
        Position other = bed.Candidates.Positions.Seed(PositionStatus.Open);
        JobApplication foreign = await bed.ApplyAsync(other);
        bed.Actor = bed.AsHilal();

        BulkMoveRefusedException refused = await Should.ThrowAsync<BulkMoveRefusedException>(() => MoveSeveralAsync(bed, ApplicationStage.Screening, [foreign], MoveReason.MeetsMustHaves, positionId: other.Id));

        refused.Refused.ShouldBe([new BulkMoveRefusal(foreign.Id, null, PipelineDecisions.NotFoundCode)]);
    }

    [Fact]
    public async Task S0020_AC5_a_batch_changed_meanwhile_at_save_time_is_refused_naming_every_application_of_the_batch()
    {
        // Review round 1, I-2: another decision committed between the lock and the save (the xmin check fails); the
        // answer still names every application, as "changed meanwhile" (which one changed is not known), in request order.
        var bed = new PipelineTestBed();
        List<JobApplication> applications = await InStageAsync(bed, ApplicationStage.Screening, 2);
        string BusinessId(JobApplication a) => bed.Candidates.Store.Candidates.Single(c => c.Id == a.CandidateId).BusinessId;
        bed.Log.ChangedOnNextSave = true;

        BulkMoveRefusedException refused = await Should.ThrowAsync<BulkMoveRefusedException>(() =>
            MoveSeveralAsync(bed, ApplicationStage.Screening, [applications[1], applications[0]], MoveReason.MeetsMustHaves, Note));

        refused.Refused.ShouldBe(
        [
            new BulkMoveRefusal(applications[1].Id, BusinessId(applications[1]), ConflictException.ApplicationChanged),
            new BulkMoveRefusal(applications[0].Id, BusinessId(applications[0]), ConflictException.ApplicationChanged),
        ]);
        bed.Log.Entries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task S0020_AC5_the_write_path_refuses_Other_without_a_note_even_past_the_validator(string? note)
    {
        // Review round 1, I-3: defence in depth — the write path itself refuses Other without a note, so no caller can
        // record an Other move that says nothing.
        var bed = new PipelineTestBed();
        List<JobApplication> applications = await InStageAsync(bed, ApplicationStage.Screening, 2);
        bed.Log.Calls.Clear();

        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.Decisions.DecideManyAsync(
            bed.Position.Id,
            ApplicationStage.Screening,
            [.. applications.Select(a => new BulkMoveItem(a.Id, bed.VersionOf(a)))],
            note,
            (application, now) => application.Move(ApplicationStage.Interview, MoveReason.Other, now),
            PipelineTestBed.Ct));

        MoveReasonCommandTests.Fields(refused).ShouldBe([("note", DecisionRules.NoteRequired)]);
        bed.Log.Entries.ShouldBeEmpty();
        bed.Log.Calls.ShouldNotContain("save");
    }

    private static IEnumerable<(string Property, string Code)> Errors(ValidationResult result) => result.Errors.Select(e => (e.PropertyName, e.ErrorMessage));

    private static MoveApplicationsCommand Command(string from = "Screening", int count = 1, string reason = nameof(MoveReason.MeetsMustHaves), string? note = null, IReadOnlyList<BulkMoveItem>? items = null) =>
        new(Guid.NewGuid(), from, items ?? [.. Enumerable.Range(0, count).Select(_ => new BulkMoveItem(Guid.NewGuid(), 1))], reason, note);

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void S0020_AC5_no_application_or_more_than_50_is_refused(int count) =>
        Errors(new MoveApplicationsCommandValidator().Validate(Command(count: count))).ShouldBe([("Items", DecisionRules.BulkSize)]);

    [Fact]
    public void S0020_AC5_a_missing_list_or_the_same_application_twice_is_refused_and_1_and_50_are_accepted()
    {
        var validator = new MoveApplicationsCommandValidator();
        Guid id = Guid.NewGuid();
        Errors(validator.Validate(Command(items: null) with { Items = null })).ShouldBe([("Items", DecisionRules.BulkSize)]);
        Errors(validator.Validate(Command(items: [new(id, 1), new(id, 2)]))).ShouldBe([("Items", DecisionRules.BulkDuplicate)]);
        validator.Validate(Command(count: 1)).IsValid.ShouldBeTrue();
        validator.Validate(Command(count: 50)).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Outcome", nameof(MoveReason.OfferAccepted), "FromStage", "applications.stage-invalid")]
    [InlineData("", nameof(MoveReason.OfferAccepted), "FromStage", "validation.required")]
    [InlineData("screening", nameof(MoveReason.MeetsMustHaves), "FromStage", "applications.stage-invalid")]
    [InlineData("Screening", "", "Reason", DecisionRules.ReasonRequired)]
    [InlineData("Screening", "meetsMustHaves", "Reason", DecisionRules.ReasonInvalid)]
    [InlineData("Screening", nameof(MoveReason.OfferAccepted), "Reason", DecisionRules.ReasonNotAllowed)]
    [InlineData("Interview", nameof(MoveReason.MeetsMustHaves), "Reason", DecisionRules.ReasonNotAllowed)]
    [InlineData("Offer", nameof(MoveReason.InterviewPositive), "Reason", DecisionRules.ReasonNotAllowed)]
    public void S0020_AC5_the_stage_must_have_a_next_one_and_the_reason_must_be_on_its_list(string from, string reason, string field, string code) =>
        Errors(new MoveApplicationsCommandValidator().Validate(Command(from, reason: reason))).ShouldBe([(field, code)]);

    [Theory]
    [InlineData(nameof(MoveReason.Other), null, DecisionRules.NoteRequired)]
    [InlineData(nameof(MoveReason.Other), "   ", DecisionRules.NoteRequired)]
    [InlineData(nameof(MoveReason.MeetsMustHaves), "123456789", DecisionRules.RationaleTooShort)]
    [InlineData(nameof(MoveReason.MeetsMustHaves), "   ", null)]
    [InlineData(nameof(MoveReason.MeetsMustHaves), null, null)]
    [InlineData(nameof(MoveReason.Other), "1234567890", null)]
    public void S0020_AC5_Other_needs_a_note_and_a_written_note_keeps_the_rationale_s_bounds(string reason, string? note, string? code)
    {
        ValidationResult result = new MoveApplicationsCommandValidator().Validate(Command(reason: reason, note: note));
        if (code is null)
        {
            result.IsValid.ShouldBeTrue();
        }
        else
        {
            Errors(result).ShouldBe([("Note", code)]);
        }

        Errors(new MoveApplicationsCommandValidator().Validate(Command(note: new string('n', 1001)))).ShouldBe([("Note", DecisionRules.RationaleTooLong)]);
        new MoveApplicationsCommandValidator().Validate(Command(note: new string('n', 1000))).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void S0020_AC7_the_command_s_text_form_leaves_the_note_out()
    {
        Command(note: "A note that must never reach a log line").ToString().ShouldNotContain("never reach");
    }
}
