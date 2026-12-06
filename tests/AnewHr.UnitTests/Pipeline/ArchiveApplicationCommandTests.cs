using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>Spec 0011, AC-3, AC-4 and AC-8 at the handler: archive in every stage with every reason, restore, and their refusals.</summary>
public sealed class ArchiveApplicationCommandTests
{
    public static TheoryData<ApplicationStage, ArchiveReason> EveryStageAndReason()
    {
        var data = new TheoryData<ApplicationStage, ArchiveReason>();
        foreach (ApplicationStage stage in Enum.GetValues<ApplicationStage>())
        {
            foreach (ArchiveReason reason in Enum.GetValues<ArchiveReason>())
            {
                data.Add(stage, reason);
            }
        }

        return data;
    }

    private static async Task<JobApplication> InStageAsync(PipelineTestBed bed, ApplicationStage stage)
    {
        JobApplication application = await bed.ApplyAsync();
        for (ApplicationStage next = ApplicationStage.Interview; next <= stage; next++)
        {
            await bed.MoveAsync(application, next);
        }

        return application;
    }

    [Theory]
    [MemberData(nameof(EveryStageAndReason))]
    public async Task AC3_HR_archives_an_application_in_each_stage_with_each_reason_and_it_keeps_its_stage(ApplicationStage stage, ArchiveReason reason)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await InStageAsync(bed, stage);
        int entries = bed.Log.Entries.Count;

        ApplicationView view = await bed.ArchiveAsync(application, reason, "Archived for a reason a person wrote.");

        (view.Stage, view.Archived, view.ArchiveReason, view.ArchivedAt).ShouldBe((stage, true, (ArchiveReason?)reason, (DateTimeOffset?)bed.Time.GetUtcNow()));
        (AuditLogEntry entry, AuditRationale? rationale) = bed.Log.Entries[^1];
        bed.Log.Entries.Count.ShouldBe(entries + 1);
        (entry.Action, entry.FromStage, entry.ToStage, entry.ArchiveReason).ShouldBe((AuditAction.ApplicationArchived, stage, stage, (ArchiveReason?)reason));
        rationale.ShouldNotBeNull().Text.ShouldBe("Archived for a reason a person wrote.");
        view.History[^1].ShouldBe(new HistoryLineView(bed.Time.GetUtcNow(), "Sena Specialist", ApplicationHistoryAction.Archived, stage, stage, reason, "Archived for a reason a person wrote."));
        (await bed.PipelineAsync(bed.Position.Id)).Applications.Single(a => a.Id == application.Id).ShouldSatisfyAllConditions(
            a => a.Archived.ShouldBeTrue(),
            a => a.Stage.ShouldBe(stage),
            a => a.ArchiveReason.ShouldBe(reason));
    }

    [Fact]
    public async Task AC3_an_archived_application_is_not_archived_again_and_nothing_is_written()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        await bed.ArchiveAsync(application, ArchiveReason.NoResponse);
        var before = PipelineTestBed.StateOf(application);

        (await Should.ThrowAsync<ConflictException>(() => bed.ArchiveAsync(application, ArchiveReason.Other))).Code.ShouldBe(ConflictException.ApplicationArchived);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC3_an_application_whose_retention_end_has_passed_can_still_be_archived()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync(retentionEndsOn: bed.Today);
        bed.Time.Advance(TimeSpan.FromDays(3));

        ApplicationView view = await bed.ArchiveAsync(application, ArchiveReason.PositionClosedOrFilled);

        (view.Archived, view.RetentionEnded).ShouldBe((true, true));
        bed.Log.Entries.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AC5_an_archive_from_an_outdated_view_is_refused_and_the_move_made_meanwhile_stays()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        uint loaded = bed.VersionOf(application);
        await bed.MoveAsync(application, ApplicationStage.Interview, version: loaded);

        (await Should.ThrowAsync<ConflictException>(() => bed.ArchiveAsync(application, version: loaded))).Code.ShouldBe(ConflictException.ApplicationChanged);
        (application.Stage, application.IsArchived).ShouldBe((ApplicationStage.Interview, false));
        bed.Log.Entries.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(ApplicationStage.Screening)]
    [InlineData(ApplicationStage.Offer)]
    [InlineData(ApplicationStage.Outcome)]
    public async Task AC4_HR_restores_an_archived_application_to_the_stage_it_was_archived_from(ApplicationStage stage)
    {
        var bed = new PipelineTestBed();
        JobApplication application = await InStageAsync(bed, stage);
        await bed.ArchiveAsync(application, ArchiveReason.CandidateWithdrew);
        bed.Time.Advance(TimeSpan.FromHours(2));

        ApplicationView view = await bed.RestoreAsync(application, "Withdrew by mistake, the candidate confirmed.");

        (view.Stage, view.Archived, view.ArchiveReason, view.InStageSince).ShouldBe((stage, false, (ArchiveReason?)null, bed.Time.GetUtcNow()));
        view.History.TakeLast(2).Select(h => h.Action).ShouldBe([ApplicationHistoryAction.Archived, ApplicationHistoryAction.Restored]);
        view.History[^1].ShouldBe(new HistoryLineView(bed.Time.GetUtcNow(), "Sena Specialist", ApplicationHistoryAction.Restored, stage, stage, null, "Withdrew by mistake, the candidate confirmed."));
        bed.Log.Entries[^1].Entry.Action.ShouldBe(AuditAction.ApplicationRestored);
    }

    [Fact]
    public async Task AC4_an_application_that_is_not_archived_is_not_restored()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();

        (await Should.ThrowAsync<ConflictException>(() => bed.RestoreAsync(application))).Code.ShouldBe(ConflictException.ApplicationNotArchived);
        bed.Log.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC4_a_restore_is_refused_once_the_retention_end_has_passed_and_the_application_stays_archived()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync(retentionEndsOn: bed.Today);
        await bed.ArchiveAsync(application);
        bed.Time.Advance(TimeSpan.FromDays(1));
        var before = PipelineTestBed.StateOf(application);

        (await Should.ThrowAsync<ConflictException>(() => bed.RestoreAsync(application))).Code.ShouldBe(ConflictException.RetentionEnded);
        PipelineTestBed.StateOf(application).ShouldBe(before);
        bed.Log.Entries.Count.ShouldBe(1);
    }
}
