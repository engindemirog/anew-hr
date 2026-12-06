using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>Spec 0011, AC-1, AC-2, AC-5 and AC-8 at the handler: moves, their refusals, and exactly one entry per move.</summary>
public sealed class MoveApplicationCommandTests
{
    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HrManager)]
    public async Task AC1_HR_moves_an_application_forward_through_every_stage_and_back_one_step(Role role)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        bed.Actor = bed.As(role);
        ApplicationStage[] path = [ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Outcome, ApplicationStage.Offer];
        ApplicationView view = null!;

        foreach (ApplicationStage to in path)
        {
            bed.Time.Advance(TimeSpan.FromHours(1));
            view = await bed.MoveAsync(application, to, $"Rationale for {to}, written by a person.");
            view.Stage.ShouldBe(to);
            view.InStageSince.ShouldBe(bed.Time.GetUtcNow());
        }

        view.History.Select(h => (h.Action, h.FromStage, h.ToStage)).ShouldBe(
        [
            (ApplicationHistoryAction.Added, null, ApplicationStage.Screening),
            (ApplicationHistoryAction.Moved, ApplicationStage.Screening, ApplicationStage.Interview),
            (ApplicationHistoryAction.Moved, ApplicationStage.Interview, ApplicationStage.Offer),
            (ApplicationHistoryAction.Moved, ApplicationStage.Offer, ApplicationStage.Outcome),
            (ApplicationHistoryAction.Moved, ApplicationStage.Outcome, ApplicationStage.Offer),
        ]);
        view.History[^1].Rationale.ShouldBe("Rationale for Offer, written by a person.");
        view.History[^1].ActorName.ShouldBe($"Staff {role}");
        bed.Log.Entries.Count.ShouldBe(4);
    }

    [Fact]
    public async Task AC8_a_move_appends_one_entry_with_actor_time_action_ids_stages_and_its_rationale_beside_it()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        Candidate candidate = bed.Candidates.Store.Candidates.Single(c => c.Id == application.CandidateId);
        string rationale = "  Line one <b>bold</b>\nline two  ";

        await bed.MoveAsync(application, ApplicationStage.Interview, rationale);

        (AuditLogEntry entry, AuditRationale? stored) = bed.Log.Entries.ShouldHaveSingleItem();
        (entry.ActorUserId, entry.At, entry.Action).ShouldBe((bed.Actor.UserId!.Value, bed.Time.GetUtcNow(), AuditAction.ApplicationMoved));
        (entry.TenantId, entry.ApplicationId, entry.CandidateId, entry.CandidateBusinessId, entry.PositionId)
            .ShouldBe((bed.Candidates.TenantId, application.Id, candidate.Id, candidate.BusinessId, bed.Position.Id));
        (entry.FromStage, entry.ToStage, entry.ArchiveReason).ShouldBe((ApplicationStage.Screening, ApplicationStage.Interview, (ArchiveReason?)null));
        (stored.ShouldNotBeNull().AuditEntryId, stored.TenantId, stored.Text).ShouldBe((entry.Id, entry.TenantId, "Line one <b>bold</b>\nline two"));
        bed.Log.Calls.ShouldBe([$"lock:{application.Id}", $"find:{application.Id}", "save"]);
    }

    [Fact]
    public async Task AC1_a_move_works_on_an_application_of_a_closed_position()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        bed.Position.Close(bed.Time.GetUtcNow());

        (await bed.MoveAsync(application, ApplicationStage.Interview)).Stage.ShouldBe(ApplicationStage.Interview);
    }

    [Theory]
    [InlineData(ApplicationStage.Screening, ApplicationStage.Offer)]
    [InlineData(ApplicationStage.Screening, ApplicationStage.Outcome)]
    [InlineData(ApplicationStage.Screening, ApplicationStage.Screening)]
    [InlineData(ApplicationStage.Outcome, ApplicationStage.Outcome)]
    [InlineData(ApplicationStage.Outcome, ApplicationStage.Interview)]
    public async Task AC2_a_skip_or_a_move_to_the_current_stage_is_refused_and_changes_nothing(ApplicationStage from, ApplicationStage to)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        for (ApplicationStage next = ApplicationStage.Interview; next <= from; next++)
        {
            await bed.MoveAsync(application, next);
        }

        var before = PipelineTestBed.StateOf(application);
        int entries = bed.Log.Entries.Count;

        (await Should.ThrowAsync<ConflictException>(() => bed.MoveAsync(application, to))).Code.ShouldBe(ConflictException.StageTransition);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.Count.ShouldBe(entries);
    }

    [Fact]
    public async Task AC2_an_archived_application_is_not_moved()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        await bed.ArchiveAsync(application);
        var before = PipelineTestBed.StateOf(application);

        (await Should.ThrowAsync<ConflictException>(() => bed.MoveAsync(application, ApplicationStage.Interview))).Code.ShouldBe(ConflictException.ApplicationArchived);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC2_a_retention_end_of_today_still_allows_a_move()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync(retentionEndsOn: bed.Today);

        (await bed.MoveAsync(application, ApplicationStage.Interview)).RetentionEnded.ShouldBeFalse();
    }

    [Fact]
    public async Task AC2_a_retention_end_of_yesterday_refuses_the_move_and_changes_nothing()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync(retentionEndsOn: bed.Today);
        bed.Time.Advance(TimeSpan.FromDays(1));
        var before = PipelineTestBed.StateOf(application);

        (await Should.ThrowAsync<ConflictException>(() => bed.MoveAsync(application, ApplicationStage.Interview))).Code.ShouldBe(ConflictException.RetentionEnded);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.ShouldBeEmpty();
        (await bed.GetAsync(application.Id)).RetentionEnded.ShouldBeTrue();
    }

    [Fact]
    public async Task AC5_a_move_from_an_outdated_view_is_refused_as_changed_meanwhile_and_the_other_move_stays()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        uint loaded = bed.VersionOf(application);
        await bed.MoveAsync(application, ApplicationStage.Interview, version: loaded);

        (await Should.ThrowAsync<ConflictException>(() => bed.MoveAsync(application, ApplicationStage.Interview, version: loaded))).Code.ShouldBe(ConflictException.ApplicationChanged);
        application.Stage.ShouldBe(ApplicationStage.Interview);
        bed.Log.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC5_a_row_changed_at_save_answers_changed_meanwhile_and_rolls_the_move_back()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        var before = PipelineTestBed.StateOf(application);
        bed.Log.ChangedOnNextSave = true;

        (await Should.ThrowAsync<ConflictException>(() => bed.MoveAsync(application, ApplicationStage.Interview))).Code.ShouldBe(ConflictException.ApplicationChanged);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC7_an_unknown_application_is_not_found_and_nothing_is_written()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();

        await Should.ThrowAsync<NotFoundException>(() =>
            new Application.Features.Pipeline.Commands.MoveApplication.MoveApplicationCommandHandler(bed.Decisions)
                .Handle(new(Guid.NewGuid(), "Interview", nameof(MoveReason.MeetsMustHaves), PipelineTestBed.Rationale, bed.VersionOf(application)), PipelineTestBed.Ct));
        bed.Log.Entries.ShouldBeEmpty();
    }
}
