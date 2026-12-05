using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>Spec 0011, AC-6 and AC-7 at the handler: the pipeline and the application view, masked, through the row rule.</summary>
public sealed class PipelineQueryTests
{
    [Fact]
    public async Task AC6_the_pipeline_lists_the_positions_applications_oldest_first_with_their_stage_and_archive_state()
    {
        var bed = new PipelineTestBed();
        JobApplication first = await bed.ApplyAsync();
        JobApplication second = await bed.ApplyAsync();
        JobApplication third = await bed.ApplyAsync();
        await bed.MoveAsync(second, ApplicationStage.Interview);
        await bed.ArchiveAsync(third, ArchiveReason.NoResponse);

        PositionPipelineView pipeline = await bed.PipelineAsync(bed.Position.Id);

        (pipeline.PositionId, pipeline.PositionBusinessId, pipeline.PositionTitle, pipeline.PositionStatus)
            .ShouldBe((bed.Position.Id, bed.Position.BusinessId, bed.Position.Title, PositionStatus.Open));
        pipeline.Applications.Select(a => (a.Id, a.Stage, a.Archived, a.ArchiveReason)).ShouldBe(
        [
            (first.Id, ApplicationStage.Screening, false, null),
            (second.Id, ApplicationStage.Interview, false, null),
            (third.Id, ApplicationStage.Screening, true, ArchiveReason.NoResponse),
        ]);
        pipeline.Applications[0].CandidateBusinessId.ShouldBe("A-0001");
        pipeline.Applications.ShouldAllBe(a => a.Masked);
    }

    [Fact]
    public async Task AC6_the_application_view_shows_the_masked_heading_position_stage_dates_and_the_history_from_added()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();

        ApplicationView view = await bed.GetAsync(application.Id);

        (view.CandidateBusinessId, view.PositionId, view.PositionBusinessId, view.PositionTitle).ShouldBe(("A-0001", bed.Position.Id, bed.Position.BusinessId, bed.Position.Title));
        (view.Stage, view.Masked, view.AppliedAt, view.InStageSince, view.Archived, view.RetentionEnded).ShouldBe((ApplicationStage.Screening, true, application.AppliedAt, application.AppliedAt, false, false));
        view.History.ShouldHaveSingleItem().ShouldBe(new HistoryLineView(application.AppliedAt, "Sena Specialist", ApplicationHistoryAction.Added, null, ApplicationStage.Screening, null, null));
        view.Version.ShouldBe(bed.VersionOf(application));
    }

    [Fact]
    public async Task AC6_the_positions_Hiring_Manager_reads_its_pipeline_and_applications()
    {
        var bed = new PipelineTestBed();
        JobApplication application = await bed.ApplyAsync();
        await bed.MoveAsync(application, ApplicationStage.Interview, "Visible to the hiring manager too.");
        bed.Actor = bed.AsHilal();

        (await bed.PipelineAsync(bed.Position.Id)).Applications.ShouldHaveSingleItem().Id.ShouldBe(application.Id);
        (await bed.GetAsync(application.Id)).History[^1].Rationale.ShouldBe("Visible to the hiring manager too.");
    }

    [Fact]
    public async Task AC7_a_Hiring_Manager_gets_not_found_for_a_position_and_application_not_naming_them_as_for_an_unknown_id()
    {
        var bed = new PipelineTestBed();
        Position foreign = bed.Candidates.Positions.Seed(PositionStatus.Open);
        JobApplication application = await bed.ApplyAsync(foreign);
        bed.Actor = bed.AsHilal();

        await Should.ThrowAsync<NotFoundException>(() => bed.PipelineAsync(foreign.Id));
        await Should.ThrowAsync<NotFoundException>(() => bed.GetAsync(application.Id));
        await Should.ThrowAsync<NotFoundException>(() => bed.PipelineAsync(Guid.NewGuid()));
        await Should.ThrowAsync<NotFoundException>(() => bed.GetAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task AC6_a_draft_position_has_an_empty_pipeline()
    {
        var bed = new PipelineTestBed();
        Position draft = bed.Candidates.Positions.Seed(PositionStatus.Draft);

        PositionPipelineView pipeline = await bed.PipelineAsync(draft.Id);

        (pipeline.PositionStatus, pipeline.Applications.Count).ShouldBe((PositionStatus.Draft, 0));
    }
}
