using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Positions.Commands.EditPosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Positions;

/// <summary>Spec 0008, AC-5 (edit a draft, not an open or closed one, never from an outdated view), AC-3, AC-9.</summary>
public sealed class EditPositionCommandTests
{
    private static CancellationToken Ct => PositionTestBed.Ct;

    private static Task<PositionChanged> EditAsync(PositionTestBed bed, Position position, uint? version = null, Guid? hiringManager = null, string title = " Data Engineer ") =>
        new EditPositionCommandHandler(bed.Management, bed.Time)
            .Handle(new EditPositionCommand(position.Id, title, " Data ", hiringManager, "New text\n", version ?? bed.VersionOf(position)), Ct);

    [Fact]
    public async Task AC5_a_draft_is_edited_and_shows_the_new_values()
    {
        var bed = new PositionTestBed();
        Position draft = bed.Seed();
        uint loaded = bed.VersionOf(draft);

        PositionChanged changed = await EditAsync(bed, draft, loaded, hiringManager: bed.Hilal.Id);

        draft.Title.ShouldBe("Data Engineer");
        draft.Unit.ShouldBe("Data");
        draft.HiringManagerUserId.ShouldBe(bed.Hilal.Id);
        draft.PostingText.ShouldBe("New text\n");
        draft.Status.ShouldBe(PositionStatus.Draft);
        changed.Version.ShouldNotBe(loaded);
        changed.Version.ShouldBe(bed.VersionOf(draft));
    }

    [Theory]
    [InlineData(PositionStatus.Open)]
    [InlineData(PositionStatus.Closed)]
    public async Task AC5_an_open_or_closed_position_is_not_edited(PositionStatus status)
    {
        var bed = new PositionTestBed();
        Position position = bed.Seed(status);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, position));

        refused.Code.ShouldBe(ConflictException.PositionNotDraft);
        position.Title.ShouldBe("Backend Developer");
        bed.Store.ChangeRecords.ShouldBeEmpty();
        bed.Store.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task AC5_an_edit_from_an_outdated_view_is_refused_as_changed_meanwhile()
    {
        var bed = new PositionTestBed();
        Position draft = bed.Seed();
        uint loaded = bed.VersionOf(draft);
        bed.Store.ChangeElsewhere(draft); // someone else saved since the form was loaded

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, draft, loaded));

        refused.Code.ShouldBe(ConflictException.PositionChanged);
        draft.Title.ShouldBe("Backend Developer");
        bed.Store.ChangeRecords.ShouldBeEmpty();
        bed.Store.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task AC5_a_change_saved_between_loading_and_saving_is_refused_as_changed_meanwhile()
    {
        var bed = new PositionTestBed();
        Position draft = bed.Seed();
        bed.Store.ChangedOnNextSave = true; // the row-version check fails at save

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, draft));

        refused.Code.ShouldBe(ConflictException.PositionChanged);
        bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_position_is_not_found()
    {
        var bed = new PositionTestBed();
        Position elsewhere = Position.Create(Guid.NewGuid(), Guid.NewGuid(), 2026, 1, "X", "Y", null, "Z", Guid.NewGuid(), PositionTestBed.Start);

        await Should.ThrowAsync<NotFoundException>(() => EditAsync(bed, elsewhere, version: 1));
    }

    [Theory]
    [MemberData(nameof(CreatePositionCommandTests.IneligibleHiringManagers), MemberType = typeof(CreatePositionCommandTests))]
    public async Task AC3_an_edit_naming_an_ineligible_hiring_manager_is_refused_and_changes_nothing(string who)
    {
        var bed = new PositionTestBed();
        Position draft = bed.Seed(hiringManager: bed.Hilal.Id);
        Guid ineligible = CreatePositionCommandTests.IneligibleHiringManager(bed, who);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, draft, hiringManager: ineligible));

        refused.Code.ShouldBe(ConflictException.HiringManagerInvalid);
        draft.Title.ShouldBe("Backend Developer");
        draft.HiringManagerUserId.ShouldBe(bed.Hilal.Id);
        bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_draft_still_naming_someone_who_left_the_role_is_saved_only_with_an_eligible_one_or_none()
    {
        // Spec 0008, Clarify (A hiring manager who leaves the role).
        var bed = new PositionTestBed();
        Position draft = bed.Seed(hiringManager: bed.Hilal.Id);
        bed.Hilal.ChangeRole(Domain.Identity.Role.Employee);

        (await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, draft, hiringManager: bed.Hilal.Id))).Code.ShouldBe(ConflictException.HiringManagerInvalid);
        await EditAsync(bed, draft, hiringManager: null);

        draft.HiringManagerUserId.ShouldBeNull();
    }

    [Fact]
    public async Task AC9_an_edit_writes_one_record_from_draft_to_draft()
    {
        var bed = new PositionTestBed();
        Position draft = bed.Seed();
        bed.Time.Advance(TimeSpan.FromMinutes(5));

        await EditAsync(bed, draft);

        PositionChangeRecord record = bed.Store.ChangeRecords.ShouldHaveSingleItem();
        (record.Kind, record.PositionId, record.ActorUserId, record.At).ShouldBe((PositionChangeKind.Edited, draft.Id, bed.Specialist.Id, bed.Time.GetUtcNow()));
        (record.OldStatus, record.NewStatus).ShouldBe((PositionStatus.Draft, PositionStatus.Draft));
    }
}
