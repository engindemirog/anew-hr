using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Positions.Commands.ClosePosition;
using AnewHr.Application.Features.Positions.Commands.EditPosition;
using AnewHr.Application.Features.Positions.Commands.OpenPosition;
using AnewHr.Application.Features.Positions.Commands.ReopenPosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Positions;

/// <summary>Spec 0008, AC-6 (open, close, reopen; every other change refused), AC-5 (outdated view), AC-9 (records).</summary>
public sealed class PositionTransitionCommandTests
{
    private static CancellationToken Ct => PositionTestBed.Ct;

    public enum Change
    {
        Open,
        Close,
        Reopen,
    }

    private static Task<PositionChanged> ApplyAsync(PositionTestBed bed, Change change, Guid positionId, uint version) => change switch
    {
        Change.Open => new OpenPositionCommandHandler(bed.Management, bed.Time).Handle(new OpenPositionCommand(positionId, version), Ct),
        Change.Close => new ClosePositionCommandHandler(bed.Management, bed.Time).Handle(new ClosePositionCommand(positionId, version), Ct),
        _ => new ReopenPositionCommandHandler(bed.Management, bed.Time).Handle(new ReopenPositionCommand(positionId, version), Ct),
    };

    private static Task<PositionChanged> ApplyAsync(PositionTestBed bed, Change change, Position position) =>
        ApplyAsync(bed, change, position.Id, bed.VersionOf(position));

    public static TheoryData<Change, PositionStatus, PositionStatus, PositionChangeKind> Allowed => new()
    {
        { Change.Open, PositionStatus.Draft, PositionStatus.Open, PositionChangeKind.Opened },
        { Change.Close, PositionStatus.Draft, PositionStatus.Closed, PositionChangeKind.Closed },
        { Change.Close, PositionStatus.Open, PositionStatus.Closed, PositionChangeKind.Closed },
        { Change.Reopen, PositionStatus.Closed, PositionStatus.Open, PositionChangeKind.Reopened },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public async Task AC6_and_AC9_an_allowed_change_moves_the_status_and_writes_one_record(Change change, PositionStatus from, PositionStatus to, PositionChangeKind kind)
    {
        var bed = new PositionTestBed();
        Position position = bed.Seed(from);
        uint loaded = bed.VersionOf(position);
        bed.Time.Advance(TimeSpan.FromHours(1));

        PositionChanged changed = await ApplyAsync(bed, change, position.Id, loaded);

        position.Status.ShouldBe(to);
        changed.Version.ShouldNotBe(loaded);
        PositionChangeRecord record = bed.Store.ChangeRecords.ShouldHaveSingleItem();
        record.Kind.ShouldBe(kind);
        record.PositionId.ShouldBe(position.Id);
        record.ActorUserId.ShouldBe(bed.Specialist.Id);
        record.At.ShouldBe(bed.Time.GetUtcNow());
        record.OldStatus.ShouldBe(from);
        record.NewStatus.ShouldBe(to);
    }

    public static TheoryData<Change, PositionStatus> Refused => new()
    {
        { Change.Open, PositionStatus.Open },
        { Change.Open, PositionStatus.Closed },
        { Change.Close, PositionStatus.Closed },
        { Change.Reopen, PositionStatus.Draft },
        { Change.Reopen, PositionStatus.Open },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task AC6_every_other_change_is_refused_and_writes_nothing(Change change, PositionStatus from)
    {
        var bed = new PositionTestBed();
        Position position = bed.Seed(from);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => ApplyAsync(bed, change, position));

        refused.Code.ShouldBe(ConflictException.PositionTransition);
        position.Status.ShouldBe(from);
        bed.Store.ChangeRecords.ShouldBeEmpty();
        bed.Store.Saves.ShouldBe(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\t ")]
    public async Task AC6_opening_with_an_empty_posting_text_is_refused_with_its_reason(string postingText)
    {
        var bed = new PositionTestBed();
        Position draft = bed.Seed(postingText: postingText);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => ApplyAsync(bed, Change.Open, draft));

        refused.Code.ShouldBe(ConflictException.PostingTextRequired);
        draft.Status.ShouldBe(PositionStatus.Draft);
        bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(Change.Open, PositionStatus.Draft)]
    [InlineData(Change.Close, PositionStatus.Open)]
    [InlineData(Change.Reopen, PositionStatus.Closed)]
    public async Task AC6_a_change_from_an_outdated_view_is_refused_as_changed_meanwhile(Change change, PositionStatus from)
    {
        var bed = new PositionTestBed();
        Position position = bed.Seed(from);
        uint loaded = bed.VersionOf(position);
        bed.Store.ChangeElsewhere(position);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => ApplyAsync(bed, change, position.Id, loaded));

        refused.Code.ShouldBe(ConflictException.PositionChanged);
        position.Status.ShouldBe(from);
        bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC6_a_status_change_saved_meanwhile_at_the_row_is_refused_as_changed_meanwhile()
    {
        var bed = new PositionTestBed();
        Position draft = bed.Seed();
        bed.Store.ChangedOnNextSave = true;

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => ApplyAsync(bed, Change.Close, draft));

        refused.Code.ShouldBe(ConflictException.PositionChanged);
        bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(Change.Open)]
    [InlineData(Change.Close)]
    [InlineData(Change.Reopen)]
    public async Task An_unknown_position_is_not_found(Change change)
    {
        var bed = new PositionTestBed();

        await Should.ThrowAsync<NotFoundException>(() => ApplyAsync(bed, change, Guid.NewGuid(), 1));
    }
}
