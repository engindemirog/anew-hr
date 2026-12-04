using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Criteria;

/// <summary>
/// Spec 0009, Requirements 1–5 (AC-1 to AC-5): a position's criteria — added last, edited, moved one place,
/// removed with no gap; a draft only; at most 30; no text twice; every change moves the revision.
/// </summary>
public sealed class PositionCriteriaTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static Position Draft() =>
        Position.Create(Guid.NewGuid(), Guid.NewGuid(), 2026, 1, "Backend Developer", "Engineering", null, "We are hiring.", Guid.NewGuid(), Now);

    private static Position WithCriteria(params string[] texts)
    {
        Position position = Draft();
        foreach (string text in texts)
        {
            position.AddCriterion(Guid.NewGuid(), text, CriterionType.Required, "CV", Now);
        }

        return position;
    }

    private static string[] Texts(Position position) => [.. position.Criteria.Select(c => c.Text)];

    private static Guid IdOf(Position position, string text) => position.Criteria.Single(c => c.Text == text).Id;

    private static CriteriaRefusal Refusal(Action change) => Should.Throw<CriteriaChangeRefusedException>(change).Reason;

    [Fact]
    public void AC1_a_criterion_is_added_last_with_its_trimmed_text_type_and_note()
    {
        Position position = WithCriteria("A", "B");
        Guid id = Guid.NewGuid();

        CriterionChange change = position.AddCriterion(id, "  5+ years of backend  ", CriterionType.Preferred, "  CV, experience\nreference call  ", Now);

        Texts(position).ShouldBe(["A", "B", "5+ years of backend"]);
        Criterion added = position.Criteria[2];
        (added.Id, added.TenantId, added.PositionId, added.Type, added.VerifiabilityNote, added.SortOrder, added.CreatedAt, added.RemovedAt)
            .ShouldBe((id, position.TenantId, position.Id, CriterionType.Preferred, "CV, experience\nreference call", 3, Now, (DateTimeOffset?)null));
        change.ShouldBe(new CriterionChange(id, CriterionChangeKind.Added, null, CriterionType.Preferred, null, 3));
    }

    [Fact]
    public void AC1_the_30th_criterion_is_accepted_and_a_31st_is_refused_with_nothing_changed()
    {
        Position position = WithCriteria([.. Enumerable.Range(1, Position.MaxCriteria - 1).Select(i => $"Criterion {i}")]);

        position.AddCriterion(Guid.NewGuid(), "Criterion 30", CriterionType.Required, "CV", Now);
        int revision = position.CriteriaRevision;

        Refusal(() => position.AddCriterion(Guid.NewGuid(), "Criterion 31", CriterionType.Required, "CV", Now)).ShouldBe(CriteriaRefusal.Limit);
        position.Criteria.Count.ShouldBe(30);
        position.CriteriaRevision.ShouldBe(revision);
    }

    [Fact]
    public void AC1_a_removed_criterion_frees_its_place_under_the_limit()
    {
        Position position = WithCriteria([.. Enumerable.Range(1, Position.MaxCriteria).Select(i => $"Criterion {i}")]);
        position.RemoveCriterion(IdOf(position, "Criterion 7"), Now);

        position.AddCriterion(Guid.NewGuid(), "Criterion 31", CriterionType.Required, "CV", Now);

        position.Criteria.Count.ShouldBe(30);
    }

    [Theory]
    [InlineData("Backend experience")]
    [InlineData("backend EXPERIENCE")]
    [InlineData("  Backend experience ")]
    public void AC2_the_same_text_twice_in_one_position_is_refused_ignoring_case_and_surrounding_spaces(string twin)
    {
        Position position = WithCriteria("Backend experience");

        Refusal(() => position.AddCriterion(Guid.NewGuid(), twin, CriterionType.Required, "CV", Now)).ShouldBe(CriteriaRefusal.Duplicate);
        Texts(position).ShouldBe(["Backend experience"]);
    }

    [Fact]
    public void AC2_an_edit_to_another_criterions_text_is_refused_and_its_own_text_is_accepted()
    {
        Position position = WithCriteria("A", "B");
        Guid b = IdOf(position, "B");

        Refusal(() => position.EditCriterion(b, " a ", CriterionType.Required, "CV")).ShouldBe(CriteriaRefusal.Duplicate);
        position.EditCriterion(b, " b ", CriterionType.Preferred, "Interview");

        Texts(position).ShouldBe(["A", "b"]);
    }

    [Fact]
    public void AC2_the_same_text_on_another_position_and_the_text_of_a_removed_criterion_are_accepted()
    {
        Position first = WithCriteria("Backend experience");
        Position second = WithCriteria("Other");
        second.AddCriterion(Guid.NewGuid(), "Backend experience", CriterionType.Required, "CV", Now);
        first.RemoveCriterion(IdOf(first, "Backend experience"), Now);

        first.AddCriterion(Guid.NewGuid(), "Backend experience", CriterionType.Required, "CV", Now);

        Texts(first).ShouldBe(["Backend experience"]);
        Texts(second).ShouldBe(["Other", "Backend experience"]);
    }

    [Fact]
    public void AC2_dotted_and_dotless_I_count_as_different_texts()
    {
        // Plan 0009, Risks: the comparison is ordinal ignoring case, not culture-aware (BR-12c).
        Position position = WithCriteria("İngilizce");

        position.AddCriterion(Guid.NewGuid(), "ingilizce", CriterionType.Required, "CV", Now);

        position.Criteria.Count.ShouldBe(2);
    }

    [Fact]
    public void AC3_an_edit_changes_text_type_and_note_and_keeps_the_place()
    {
        Position position = WithCriteria("A", "B");
        Guid b = IdOf(position, "B");

        CriterionChange change = position.EditCriterion(b, " B2 ", CriterionType.Preferred, " Interview ");

        Criterion edited = position.Criteria[1];
        (edited.Id, edited.Text, edited.Type, edited.VerifiabilityNote, edited.SortOrder).ShouldBe((b, "B2", CriterionType.Preferred, "Interview", 2));
        change.ShouldBe(new CriterionChange(b, CriterionChangeKind.Edited, CriterionType.Required, CriterionType.Preferred, 2, 2));
    }

    [Fact]
    public void AC3_a_removed_criterion_leaves_the_list_and_the_rest_keep_their_order_with_no_gap()
    {
        Position position = WithCriteria("A", "B", "C", "D");
        Guid b = IdOf(position, "B");

        CriterionChange change = position.RemoveCriterion(b, Now);

        Texts(position).ShouldBe(["A", "C", "D"]);
        position.Criteria.Select(c => c.SortOrder).ShouldBe([1, 2, 3]);
        position.FindCriterion(b).ShouldBeNull();
        change.ShouldBe(new CriterionChange(b, CriterionChangeKind.Removed, CriterionType.Required, null, 2, null));
    }

    [Fact]
    public void AC3_a_removed_criterion_is_kept_as_removed_not_erased()
    {
        Position position = WithCriteria("A");
        Criterion a = position.Criteria[0];

        position.RemoveCriterion(a.Id, Now);

        a.RemovedAt.ShouldBe(Now);
        a.IsRemoved.ShouldBeTrue();
        a.Text.ShouldBe("A");
    }

    [Fact]
    public void AC3_a_removed_or_unknown_criterion_is_not_found_for_every_change()
    {
        Position position = WithCriteria("A", "B");
        Guid a = IdOf(position, "A");
        position.RemoveCriterion(a, Now);

        foreach (Guid id in new[] { a, Guid.NewGuid() })
        {
            Refusal(() => position.EditCriterion(id, "X", CriterionType.Required, "CV")).ShouldBe(CriteriaRefusal.NotFound);
            Refusal(() => position.MoveCriterion(id, MoveDirection.Down)).ShouldBe(CriteriaRefusal.NotFound);
            Refusal(() => position.RemoveCriterion(id, Now)).ShouldBe(CriteriaRefusal.NotFound);
        }

        Texts(position).ShouldBe(["B"]);
    }

    [Fact]
    public void AC7_a_criterion_of_another_position_is_not_found()
    {
        Position position = WithCriteria("A");
        Position other = WithCriteria("B");

        Refusal(() => position.EditCriterion(IdOf(other, "B"), "X", CriterionType.Required, "CV")).ShouldBe(CriteriaRefusal.NotFound);
        position.FindCriterion(IdOf(other, "B")).ShouldBeNull();
    }

    [Fact]
    public void AC4_a_criterion_moves_one_place_up_or_down()
    {
        Position position = WithCriteria("A", "B", "C");
        Guid b = IdOf(position, "B");

        CriterionChange up = position.MoveCriterion(b, MoveDirection.Up);
        Texts(position).ShouldBe(["B", "A", "C"]);
        up.ShouldBe(new CriterionChange(b, CriterionChangeKind.Moved, CriterionType.Required, CriterionType.Required, 2, 1));

        CriterionChange down = position.MoveCriterion(b, MoveDirection.Down);
        Texts(position).ShouldBe(["A", "B", "C"]);
        down.ShouldBe(new CriterionChange(b, CriterionChangeKind.Moved, CriterionType.Required, CriterionType.Required, 1, 2));
        position.Criteria.Select(c => c.SortOrder).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void AC4_the_first_does_not_move_up_and_the_last_does_not_move_down()
    {
        Position position = WithCriteria("A", "B", "C");
        int revision = position.CriteriaRevision;

        Refusal(() => position.MoveCriterion(IdOf(position, "A"), MoveDirection.Up)).ShouldBe(CriteriaRefusal.CannotMove);
        Refusal(() => position.MoveCriterion(IdOf(position, "C"), MoveDirection.Down)).ShouldBe(CriteriaRefusal.CannotMove);

        Texts(position).ShouldBe(["A", "B", "C"]);
        position.CriteriaRevision.ShouldBe(revision);
    }

    [Fact]
    public void AC4_moves_after_a_removal_skip_the_removed_criterion()
    {
        Position position = WithCriteria("A", "B", "C");
        position.RemoveCriterion(IdOf(position, "B"), Now);

        position.MoveCriterion(IdOf(position, "C"), MoveDirection.Up);

        Texts(position).ShouldBe(["C", "A"]);
        position.Criteria.Select(c => c.SortOrder).ShouldBe([1, 2]);
    }

    [Theory]
    [InlineData(PositionStatus.Open)]
    [InlineData(PositionStatus.Closed)]
    public void AC5_every_criteria_change_is_refused_on_an_open_or_closed_position(PositionStatus status)
    {
        Position position = WithCriteria("A", "B");
        Guid a = IdOf(position, "A");
        if (status == PositionStatus.Open)
        {
            position.Open(Now);
        }
        else
        {
            position.Close(Now);
        }

        int revision = position.CriteriaRevision;

        Refusal(() => position.AddCriterion(Guid.NewGuid(), "C", CriterionType.Required, "CV", Now)).ShouldBe(CriteriaRefusal.NotDraft);
        Refusal(() => position.EditCriterion(a, "A2", CriterionType.Required, "CV")).ShouldBe(CriteriaRefusal.NotDraft);
        Refusal(() => position.MoveCriterion(a, MoveDirection.Down)).ShouldBe(CriteriaRefusal.NotDraft);
        Refusal(() => position.RemoveCriterion(a, Now)).ShouldBe(CriteriaRefusal.NotDraft);

        Texts(position).ShouldBe(["A", "B"]);
        position.CriteriaRevision.ShouldBe(revision);
    }

    [Fact]
    public void AC5_every_criteria_change_moves_the_revision_so_the_positions_version_moves()
    {
        Position position = Draft();
        Guid a = Guid.NewGuid();

        position.AddCriterion(a, "A", CriterionType.Required, "CV", Now);
        position.CriteriaRevision.ShouldBe(1);
        position.AddCriterion(Guid.NewGuid(), "B", CriterionType.Required, "CV", Now);
        position.EditCriterion(a, "A2", CriterionType.Preferred, "CV");
        position.CriteriaRevision.ShouldBe(3);
        position.MoveCriterion(a, MoveDirection.Down);
        position.CriteriaRevision.ShouldBe(4);
        position.RemoveCriterion(a, Now);
        position.CriteriaRevision.ShouldBe(5);
    }

    [Fact]
    public void A_new_position_has_no_criteria()
    {
        Position position = Draft();

        position.Criteria.ShouldBeEmpty();
        position.CriteriaRevision.ShouldBe(0);
    }
}
