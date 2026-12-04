using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Positions.Commands.CreatePosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Positions;

/// <summary>Spec 0008, AC-1, AC-2, AC-3 (hiring manager), AC-9 (record of a creation).</summary>
public sealed class CreatePositionCommandTests
{
    private static CancellationToken Ct => PositionTestBed.Ct;

    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HrManager)]
    public async Task AC1_an_HR_specialist_and_an_HR_manager_create_a_draft_numbered_from_001(Role role)
    {
        var bed = new PositionTestBed();
        User actor = bed.AddStaff("Hale HR", role);
        bed.Actor = bed.As(actor);

        CreatedPosition first = await bed.CreateAsync(title: " Backend Developer ", unit: " Engineering ", hiringManager: bed.Hilal.Id, postingText: "Line one\nLine two");
        CreatedPosition second = await bed.CreateAsync();

        first.BusinessId.ShouldBe("POZ-2026-001");
        second.BusinessId.ShouldBe("POZ-2026-002");
        Position stored = bed.Store.Positions.Single(p => p.Id == first.Id);
        stored.Status.ShouldBe(PositionStatus.Draft);
        stored.TenantId.ShouldBe(bed.TenantId);
        stored.Title.ShouldBe("Backend Developer");
        stored.Unit.ShouldBe("Engineering");
        stored.HiringManagerUserId.ShouldBe(bed.Hilal.Id);
        stored.PostingText.ShouldBe("Line one\nLine two");
        stored.CreatedByUserId.ShouldBe(actor.Id);
        stored.CreatedAt.ShouldBe(PositionTestBed.Start);
    }

    [Fact]
    public async Task AC1_the_year_is_the_UTC_year_of_creation_and_each_year_starts_at_001()
    {
        var bed = new PositionTestBed();
        bed.Time.SetUtcNow(new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero));
        (await bed.CreateAsync()).BusinessId.ShouldBe("POZ-2026-001");
        (await bed.CreateAsync()).BusinessId.ShouldBe("POZ-2026-002");

        bed.Time.Advance(TimeSpan.FromSeconds(1)); // 2027-01-01T00:00:00Z
        (await bed.CreateAsync()).BusinessId.ShouldBe("POZ-2027-001");
    }

    [Fact]
    public async Task AC1_the_year_does_not_follow_a_local_offset()
    {
        // 2027-01-01T01:30 in UTC+3 is still 2026 in UTC: the organization has no time zone yet.
        var bed = new PositionTestBed();
        bed.Time.SetUtcNow(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));

        (await bed.CreateAsync()).BusinessId.ShouldBe("POZ-2026-001");
    }

    [Fact]
    public async Task AC1_the_thousandth_position_of_a_year_gets_four_digits()
    {
        var bed = new PositionTestBed();
        bed.Store.Counters[(bed.TenantId, 2026)] = 999;

        (await bed.CreateAsync()).BusinessId.ShouldBe("POZ-2026-1000");
    }

    [Fact]
    public async Task AC2_two_organizations_each_start_at_001()
    {
        var store = new Support.InMemoryPositionStore();
        var acme = new PositionTestBed(store);
        var globex = new PositionTestBed(store);

        (await acme.CreateAsync()).BusinessId.ShouldBe("POZ-2026-001");
        (await globex.CreateAsync()).BusinessId.ShouldBe("POZ-2026-001");
        (await acme.CreateAsync()).BusinessId.ShouldBe("POZ-2026-002");
    }

    [Fact]
    public async Task AC2_the_number_is_taken_inside_the_creating_transaction()
    {
        var bed = new PositionTestBed();

        await bed.CreateAsync();

        bed.Store.Transactions.ShouldBe(1);
    }

    [Fact]
    public async Task AC2_a_refused_creation_takes_no_number()
    {
        var bed = new PositionTestBed();
        User employee = bed.AddStaff("Emre Employee", Role.Employee);

        await Should.ThrowAsync<ConflictException>(() => bed.CreateAsync(hiringManager: employee.Id));

        (await bed.CreateAsync()).BusinessId.ShouldBe("POZ-2026-001");
    }

    [Fact]
    public async Task AC2_a_failed_creation_takes_no_number()
    {
        var bed = new PositionTestBed();
        bed.Store.ChangedOnNextSave = true; // the save fails after the number was taken

        await Should.ThrowAsync<InvalidOperationException>(() => bed.CreateAsync()); // a defect, not a conflict (I-2)

        bed.Store.Positions.ShouldBeEmpty();
        bed.Store.ChangeRecords.ShouldBeEmpty();
        (await bed.CreateAsync()).BusinessId.ShouldBe("POZ-2026-001");
    }

    [Fact]
    public async Task AC2_a_collision_at_save_is_a_defect_not_changed_meanwhile()
    {
        // A new position has no earlier version anyone could have changed: a save conflict here means the
        // counter and the table disagree (review round 1, I-2).
        var bed = new PositionTestBed();
        bed.Store.ChangedOnNextSave = true;

        InvalidOperationException defect = await Should.ThrowAsync<InvalidOperationException>(() => bed.CreateAsync());

        defect.InnerException.ShouldBeOfType<ConflictException>().Code.ShouldBe(ConflictException.Concurrent);
        bed.Store.Positions.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC3_no_hiring_manager_is_accepted()
    {
        var bed = new PositionTestBed();

        CreatedPosition created = await bed.CreateAsync(hiringManager: null);

        bed.Store.Positions.Single(p => p.Id == created.Id).HiringManagerUserId.ShouldBeNull();
    }

    public static TheoryData<string> IneligibleHiringManagers => ["another role", "deactivated", "invited", "another organization", "unknown"];

    [Theory]
    [MemberData(nameof(IneligibleHiringManagers))]
    public async Task AC3_a_hiring_manager_who_is_not_an_active_hiring_manager_of_the_organization_is_refused(string who)
    {
        var bed = new PositionTestBed();
        Guid hiringManager = IneligibleHiringManager(bed, who);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.CreateAsync(hiringManager: hiringManager));

        refused.Code.ShouldBe(ConflictException.HiringManagerInvalid);
        bed.Store.Positions.ShouldBeEmpty();
        bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC9_a_creation_writes_one_record_without_a_status_before()
    {
        var bed = new PositionTestBed();

        CreatedPosition created = await bed.CreateAsync();

        PositionChangeRecord record = bed.Store.ChangeRecords.ShouldHaveSingleItem();
        record.Kind.ShouldBe(PositionChangeKind.Created);
        record.PositionId.ShouldBe(created.Id);
        record.ActorUserId.ShouldBe(bed.Specialist.Id);
        record.TenantId.ShouldBe(bed.TenantId);
        record.At.ShouldBe(PositionTestBed.Start);
        record.OldStatus.ShouldBeNull();
        record.NewStatus.ShouldBe(PositionStatus.Draft);
    }

    /// <summary>A person who may not be named as hiring manager (AC-3): every case the spec lists.</summary>
    internal static Guid IneligibleHiringManager(PositionTestBed bed, string who) => who switch
    {
        "another role" => bed.AddStaff("Emre Employee", Role.Employee).Id,
        "deactivated" => bed.AddStaff("Deniz Former", Role.HiringManager, UserStatus.Deactivated).Id,
        "invited" => bed.AddStaff("Ilker Invited", Role.HiringManager, UserStatus.Invited).Id,
        "another organization" => new PositionTestBed().Hilal.Id, // their directory is not this organization's
        _ => Guid.NewGuid(),
    };
}
