using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Criteria.Commands.AddCriterion;
using AnewHr.Application.Features.Criteria.Commands.EditCriterion;
using AnewHr.Application.Features.Criteria.Commands.MoveCriterion;
using AnewHr.Application.Features.Criteria.Commands.RemoveCriterion;
using AnewHr.Application.Features.Positions.Queries.GetPosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Positions;
using Shouldly;

namespace AnewHr.UnitTests.Criteria;

/// <summary>
/// Spec 0009, AC-1, AC-3 to AC-5, AC-7 and AC-8 at the handlers: each change runs in one transaction that
/// holds the position first, refuses an outdated view, writes exactly one record and answers the details;
/// a refused change writes nothing.
/// </summary>
public sealed class CriteriaCommandTests
{
    private static CancellationToken Ct => PositionTestBed.Ct;

    private static Task<PositionDetails> AddAsync(PositionTestBed bed, Position position, string text = "5+ years of backend", string type = "Required", string note = "CV", uint? version = null) =>
        new AddCriterionCommandHandler(bed.Criteria).Handle(new AddCriterionCommand(position.Id, text, type, note, version ?? bed.VersionOf(position)), Ct);

    private static Task<PositionDetails> EditAsync(PositionTestBed bed, Position position, Guid criterionId, string text = "Edited", string type = "Preferred", string note = "Interview", uint? version = null) =>
        new EditCriterionCommandHandler(bed.Criteria).Handle(new EditCriterionCommand(position.Id, criterionId, text, type, note, version ?? bed.VersionOf(position)), Ct);

    private static Task<PositionDetails> MoveAsync(PositionTestBed bed, Position position, Guid criterionId, string direction, uint? version = null) =>
        new MoveCriterionCommandHandler(bed.Criteria).Handle(new MoveCriterionCommand(position.Id, criterionId, direction, version ?? bed.VersionOf(position)), Ct);

    private static Task<PositionDetails> RemoveAsync(PositionTestBed bed, Position position, Guid criterionId, uint? version = null) =>
        new RemoveCriterionCommandHandler(bed.Criteria).Handle(new RemoveCriterionCommand(position.Id, criterionId, version ?? bed.VersionOf(position)), Ct);

    /// <summary>A draft with the given criteria, saved, with no records yet.</summary>
    private static Position DraftWith(PositionTestBed bed, params string[] texts)
    {
        Position position = bed.Seed();
        foreach (string text in texts)
        {
            position.AddCriterion(Guid.NewGuid(), text, CriterionType.Required, "CV", PositionTestBed.Start);
        }

        return position;
    }

    private static Guid IdOf(Position position, string text) => position.Criteria.Single(c => c.Text == text).Id;

    private static void NothingWritten(PositionTestBed bed)
    {
        bed.Store.CriterionRecords.ShouldBeEmpty();
        bed.Store.Saves.ShouldBe(0);
    }

    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HrManager)]
    public async Task AC1_an_HR_specialist_and_an_HR_manager_add_a_criterion_and_get_the_details_with_it_last(Role role)
    {
        var bed = new PositionTestBed();
        User actor = bed.AddStaff("Hale HR", role);
        bed.Actor = bed.As(actor);
        Position position = DraftWith(bed, "A");
        uint loaded = bed.VersionOf(position);

        PositionDetails details = await AddAsync(bed, position, " 5+ years of backend ", "Preferred", " CV, experience\nreference call ", loaded);

        details.Criteria.Select(c => (c.Text, c.Type, c.Note)).ShouldBe([("A", CriterionType.Required, "CV"), ("5+ years of backend", CriterionType.Preferred, "CV, experience\nreference call")]);
        details.Version.ShouldNotBe(loaded);
        details.Version.ShouldBe(bed.VersionOf(position));
        CriterionChangeRecord record = bed.Store.CriterionRecords.ShouldHaveSingleItem();
        (record.TenantId, record.ActorUserId, record.PositionId, record.CriterionId, record.Kind, record.At).ShouldBe(
            (bed.TenantId, actor.Id, position.Id, details.Criteria[1].Id, CriterionChangeKind.Added, PositionTestBed.Start));
        (record.TypeBefore, record.TypeAfter, record.PlaceBefore, record.PlaceAfter).ShouldBe(((CriterionType?)null, (CriterionType?)CriterionType.Preferred, (int?)null, (int?)2));
    }

    [Fact]
    public async Task AC1_a_31st_criterion_is_refused_with_limit_reached_and_nothing_changes()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, [.. Enumerable.Range(1, 30).Select(i => $"Criterion {i}")]);

        (await Should.ThrowAsync<ConflictException>(() => AddAsync(bed, position, "Criterion 31"))).Code.ShouldBe("criteria.limit");

        position.Criteria.Count.ShouldBe(30);
        NothingWritten(bed);
    }

    [Fact]
    public async Task AC2_a_duplicate_text_is_refused_as_a_duplicate_and_nothing_changes()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B");

        (await Should.ThrowAsync<ConflictException>(() => AddAsync(bed, position, " a "))).Code.ShouldBe("criteria.duplicate");
        (await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, position, IdOf(position, "B"), "A"))).Code.ShouldBe("criteria.duplicate");

        position.Criteria.Select(c => c.Text).ShouldBe(["A", "B"]);
        NothingWritten(bed);
    }

    [Fact]
    public async Task AC3_an_edit_changes_text_type_and_note_and_writes_one_record()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B");
        Guid b = IdOf(position, "B");

        PositionDetails details = await EditAsync(bed, position, b, " B2 ", "Preferred", " Interview ");

        details.Criteria[1].ShouldBe(new CriterionDetails(b, "B2", CriterionType.Preferred, "Interview", FromSuggestion: false));
        CriterionChangeRecord record = bed.Store.CriterionRecords.ShouldHaveSingleItem();
        (record.CriterionId, record.Kind, record.TypeBefore, record.TypeAfter, record.PlaceBefore, record.PlaceAfter)
            .ShouldBe((b, CriterionChangeKind.Edited, (CriterionType?)CriterionType.Required, (CriterionType?)CriterionType.Preferred, (int?)2, (int?)2));
    }

    [Fact]
    public async Task AC3_a_removal_leaves_no_gap_writes_one_record_and_the_id_is_then_not_found_for_every_change()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B", "C");
        Guid a = IdOf(position, "A");

        PositionDetails details = await RemoveAsync(bed, position, a);

        details.Criteria.Select(c => c.Text).ShouldBe(["B", "C"]);
        CriterionChangeRecord record = bed.Store.CriterionRecords.ShouldHaveSingleItem();
        (record.CriterionId, record.Kind, record.TypeBefore, record.TypeAfter, record.PlaceBefore, record.PlaceAfter)
            .ShouldBe((a, CriterionChangeKind.Removed, (CriterionType?)CriterionType.Required, (CriterionType?)null, (int?)1, (int?)null));

        await Should.ThrowAsync<NotFoundException>(() => EditAsync(bed, position, a));
        await Should.ThrowAsync<NotFoundException>(() => MoveAsync(bed, position, a, "down"));
        await Should.ThrowAsync<NotFoundException>(() => RemoveAsync(bed, position, a));
        bed.Store.CriterionRecords.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC3_a_criterion_removed_meanwhile_is_not_found_even_from_an_outdated_view()
    {
        // The edit dialog of a criterion someone else removed says "not found", not "changed meanwhile".
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B");
        Guid a = IdOf(position, "A");
        uint view = bed.VersionOf(position);
        await RemoveAsync(bed, position, a, view);

        await Should.ThrowAsync<NotFoundException>(() => EditAsync(bed, position, a, version: view));
    }

    [Fact]
    public async Task AC4_a_move_answers_the_new_order_and_writes_one_record_and_the_ends_are_refused()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B", "C");
        Guid c = IdOf(position, "C");

        PositionDetails details = await MoveAsync(bed, position, c, "up");

        details.Criteria.Select(x => x.Text).ShouldBe(["A", "C", "B"]);
        CriterionChangeRecord record = bed.Store.CriterionRecords.ShouldHaveSingleItem();
        (record.Kind, record.TypeBefore, record.TypeAfter, record.PlaceBefore, record.PlaceAfter)
            .ShouldBe((CriterionChangeKind.Moved, (CriterionType?)CriterionType.Required, (CriterionType?)CriterionType.Required, (int?)3, (int?)2));

        (await Should.ThrowAsync<ConflictException>(() => MoveAsync(bed, position, IdOf(position, "A"), "up"))).Code.ShouldBe("criteria.cannot-move");
        (await Should.ThrowAsync<ConflictException>(() => MoveAsync(bed, position, IdOf(position, "B"), "down"))).Code.ShouldBe("criteria.cannot-move");
        bed.Store.CriterionRecords.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(PositionStatus.Open)]
    [InlineData(PositionStatus.Closed)]
    public async Task AC5_every_criteria_change_on_an_open_or_closed_position_is_refused_as_not_a_draft(PositionStatus status)
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B");
        Guid a = IdOf(position, "A");
        if (status == PositionStatus.Open)
        {
            position.Open(PositionTestBed.Start);
        }
        else
        {
            position.Close(PositionTestBed.Start);
        }

        (await Should.ThrowAsync<ConflictException>(() => AddAsync(bed, position))).Code.ShouldBe("positions.not-draft");
        (await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, position, a))).Code.ShouldBe("positions.not-draft");
        (await Should.ThrowAsync<ConflictException>(() => MoveAsync(bed, position, a, "down"))).Code.ShouldBe("positions.not-draft");
        (await Should.ThrowAsync<ConflictException>(() => RemoveAsync(bed, position, a))).Code.ShouldBe("positions.not-draft");

        position.Criteria.Select(c => c.Text).ShouldBe(["A", "B"]);
        NothingWritten(bed);
    }

    [Fact]
    public async Task AC5_a_change_from_an_outdated_view_is_refused_as_changed_meanwhile_and_nothing_changes()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B");
        Guid a = IdOf(position, "A");
        uint view = bed.VersionOf(position);
        bed.Store.ChangeElsewhere(position); // a criteria change, an edit or a status change saved meanwhile

        (await Should.ThrowAsync<ConflictException>(() => AddAsync(bed, position, version: view))).Code.ShouldBe("positions.changed");
        (await Should.ThrowAsync<ConflictException>(() => EditAsync(bed, position, a, version: view))).Code.ShouldBe("positions.changed");
        (await Should.ThrowAsync<ConflictException>(() => MoveAsync(bed, position, a, "down", view))).Code.ShouldBe("positions.changed");
        (await Should.ThrowAsync<ConflictException>(() => RemoveAsync(bed, position, a, view))).Code.ShouldBe("positions.changed");

        position.Criteria.Select(c => c.Text).ShouldBe(["A", "B"]);
        NothingWritten(bed);
    }

    [Fact]
    public async Task AC5_a_row_changed_between_load_and_save_is_refused_as_changed_meanwhile()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A");
        bed.Store.ChangedOnNextSave = true;

        (await Should.ThrowAsync<ConflictException>(() => AddAsync(bed, position, "B"))).Code.ShouldBe("positions.changed");
        bed.Store.CriterionRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC7_an_unknown_position_or_a_criterion_of_another_position_is_not_found_and_nothing_changes()
    {
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A");
        Position other = DraftWith(bed, "B");
        Guid elsewhere = IdOf(other, "B");

        await Should.ThrowAsync<NotFoundException>(() => new AddCriterionCommandHandler(bed.Criteria).Handle(new AddCriterionCommand(Guid.NewGuid(), "X", "Required", "CV", 1), Ct));
        await Should.ThrowAsync<NotFoundException>(() => EditAsync(bed, position, elsewhere));
        await Should.ThrowAsync<NotFoundException>(() => MoveAsync(bed, position, elsewhere, "up"));
        await Should.ThrowAsync<NotFoundException>(() => RemoveAsync(bed, position, elsewhere));

        other.Criteria.Select(c => c.Text).ShouldBe(["B"]);
        NothingWritten(bed);
    }

    [Fact]
    public async Task AC5_each_change_holds_the_position_before_it_reads_it_and_runs_in_one_transaction()
    {
        // Plan 0009, Risks: the lock order is the position row first, then its criteria and the record (at save).
        var bed = new PositionTestBed();
        Position position = DraftWith(bed, "A", "B");

        await AddAsync(bed, position, "C");
        await EditAsync(bed, position, IdOf(position, "C"));
        await MoveAsync(bed, position, IdOf(position, "A"), "down");
        await RemoveAsync(bed, position, IdOf(position, "B"));

        bed.Store.Transactions.ShouldBe(4);
        bed.Store.Calls.ShouldBe([.. Enumerable.Repeat(new[] { $"lock:{position.Id}", $"find:{position.Id}", "save" }, 4).SelectMany(x => x)]);
        bed.Store.CriterionRecords.Select(r => r.Kind).ShouldBe([CriterionChangeKind.Added, CriterionChangeKind.Edited, CriterionChangeKind.Moved, CriterionChangeKind.Removed]);
    }
}
