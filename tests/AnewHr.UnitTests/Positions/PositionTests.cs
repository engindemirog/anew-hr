using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Positions;

/// <summary>Spec 0008, Requirements 1, 5, 6 (AC-1, AC-5, AC-6): a position, its business id and its status changes.</summary>
public sealed class PositionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static Position Draft(string postingText = "We are hiring.") =>
        Position.Create(Guid.NewGuid(), Guid.NewGuid(), 2026, 7, "  Backend Developer ", " Engineering  ", null, postingText, Guid.NewGuid(), Now);

    private static Position InStatus(PositionStatus status)
    {
        Position position = Draft();
        if (status == PositionStatus.Open)
        {
            position.Open(Now);
        }
        else if (status == PositionStatus.Closed)
        {
            position.Close(Now);
        }

        return position;
    }

    [Theory]
    [InlineData(2026, 1, "POZ-2026-001")]
    [InlineData(2026, 42, "POZ-2026-042")]
    [InlineData(2026, 999, "POZ-2026-999")]
    [InlineData(2026, 1000, "POZ-2026-1000")]
    [InlineData(2027, 12345, "POZ-2027-12345")]
    public void AC1_the_business_id_has_at_least_three_digits_and_grows_past_999(int year, int number, string expected) =>
        PositionBusinessId.Format(year, number).ShouldBe(expected);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_business_id_number_starts_at_one(int number) =>
        Should.Throw<ArgumentOutOfRangeException>(() => PositionBusinessId.Format(2026, number));

    [Fact]
    public void AC1_a_new_position_is_a_draft_with_its_business_id_and_trimmed_title_and_unit()
    {
        Guid tenantId = Guid.NewGuid(), hiringManager = Guid.NewGuid(), creator = Guid.NewGuid();
        Position position = Position.Create(Guid.NewGuid(), tenantId, 2026, 7, "  Backend Developer ", " Engineering  ", hiringManager, "  Line one\n\nLine two  ", creator, Now);

        position.Status.ShouldBe(PositionStatus.Draft);
        position.BusinessId.ShouldBe("POZ-2026-007");
        position.Year.ShouldBe(2026);
        position.Number.ShouldBe(7);
        position.TenantId.ShouldBe(tenantId);
        position.Title.ShouldBe("Backend Developer");
        position.Unit.ShouldBe("Engineering");
        position.HiringManagerUserId.ShouldBe(hiringManager);
        position.PostingText.ShouldBe("  Line one\n\nLine two  "); // user content: kept exactly as written (BR-12c)
        position.CreatedAt.ShouldBe(Now);
        position.CreatedByUserId.ShouldBe(creator);
        position.OpenedAt.ShouldBeNull();
        position.ClosedAt.ShouldBeNull();
    }

    [Fact]
    public void AC5_a_draft_is_edited_title_and_unit_trimmed_posting_text_as_written()
    {
        Position position = Draft();
        Guid hiringManager = Guid.NewGuid();

        position.Edit(" Data Engineer ", " Data ", hiringManager, "<b>Bold?</b>\n");

        position.Title.ShouldBe("Data Engineer");
        position.Unit.ShouldBe("Data");
        position.HiringManagerUserId.ShouldBe(hiringManager);
        position.PostingText.ShouldBe("<b>Bold?</b>\n");
        position.Status.ShouldBe(PositionStatus.Draft);
    }

    [Theory]
    [InlineData(PositionStatus.Open)]
    [InlineData(PositionStatus.Closed)]
    public void AC5_an_open_or_closed_position_is_not_edited(PositionStatus status)
    {
        Position position = InStatus(status);

        position.CanEdit.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => position.Edit("Other", "Other", null, "Other"));
        position.Title.ShouldBe("Backend Developer");
    }

    [Fact]
    public void AC6_a_draft_with_posting_text_opens()
    {
        Position position = Draft();

        position.CanOpen.ShouldBeTrue();
        position.Open(Now.AddHours(1));

        position.Status.ShouldBe(PositionStatus.Open);
        position.OpenedAt.ShouldBe(Now.AddHours(1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" \n\t\r\n ")]
    public void AC6_a_draft_whose_posting_text_is_empty_or_only_spaces_and_line_breaks_does_not_open(string postingText)
    {
        Position position = Draft(postingText);

        position.HasPostingText.ShouldBeFalse();
        position.CanOpen.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => position.Open(Now));
        position.Status.ShouldBe(PositionStatus.Draft);
    }

    [Theory]
    [InlineData(PositionStatus.Draft)]
    [InlineData(PositionStatus.Open)]
    public void AC6_a_draft_or_an_open_position_closes(PositionStatus status)
    {
        Position position = InStatus(status);

        position.CanClose.ShouldBeTrue();
        position.Close(Now.AddDays(1));

        position.Status.ShouldBe(PositionStatus.Closed);
        position.ClosedAt.ShouldBe(Now.AddDays(1));
    }

    [Fact]
    public void AC6_a_closed_position_reopens_as_open_and_shows_its_current_opening()
    {
        Position position = InStatus(PositionStatus.Open);
        position.Close(Now.AddDays(1));

        position.CanReopen.ShouldBeTrue();
        position.Reopen(Now.AddDays(2));

        position.Status.ShouldBe(PositionStatus.Open);
        position.OpenedAt.ShouldBe(Now.AddDays(2));
        position.ClosedAt.ShouldBeNull();
    }

    [Fact]
    public void AC6_an_open_position_is_not_opened_again()
    {
        Position position = InStatus(PositionStatus.Open);

        position.CanOpen.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => position.Open(Now));
    }

    [Fact]
    public void AC6_a_closed_position_is_not_closed_again_nor_opened_as_a_draft_would_be()
    {
        Position position = InStatus(PositionStatus.Closed);

        position.CanClose.ShouldBeFalse();
        position.CanOpen.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => position.Close(Now));
        Should.Throw<InvalidOperationException>(() => position.Open(Now));
        position.Status.ShouldBe(PositionStatus.Closed);
    }

    [Theory]
    [InlineData(PositionStatus.Draft)]
    [InlineData(PositionStatus.Open)]
    public void AC6_only_a_closed_position_reopens(PositionStatus status)
    {
        Position position = InStatus(status);

        position.CanReopen.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => position.Reopen(Now));
        position.Status.ShouldBe(status);
    }

    [Fact]
    public void AC6_nothing_returns_to_draft()
    {
        // No operation leads back to Draft: the type offers none, and every transition lands elsewhere.
        typeof(Position).GetMethods().Select(m => m.Name).ShouldNotContain(name => name.Contains("Draft", StringComparison.Ordinal));
        Position reopened = InStatus(PositionStatus.Closed);
        reopened.Reopen(Now);
        reopened.Status.ShouldBe(PositionStatus.Open);
    }
}
