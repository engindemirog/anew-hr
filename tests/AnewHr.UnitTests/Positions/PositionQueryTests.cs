using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Positions.Queries.GetPosition;
using AnewHr.Application.Features.Positions.Queries.ListHiringManagers;
using AnewHr.Application.Features.Positions.Queries.ListPositions;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Positions;

/// <summary>Spec 0008, AC-4 (the list), AC-7 (the Hiring Manager row rule), the hiring-manager picker.</summary>
public sealed class PositionQueryTests
{
    private static CancellationToken Ct => PositionTestBed.Ct;

    private static Task<ListPositionsResponse> ListAsync(PositionTestBed bed) =>
        new ListPositionsQueryHandler(bed.Visibility, bed.Store, bed.Store).Handle(new ListPositionsQuery(), Ct);

    private static Task<PositionDetails> GetAsync(PositionTestBed bed, Guid id) =>
        new GetPositionQueryHandler(bed.Management).Handle(new GetPositionQuery(id), Ct);

    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HrManager)]
    public async Task AC4_HR_sees_every_position_newest_first_with_its_hiring_manager(Role role)
    {
        var bed = new PositionTestBed();
        bed.Actor = bed.As(bed.AddStaff("Hale HR", role));
        User former = bed.AddStaff("Fikret Former", Role.HiringManager);
        Position first = bed.Seed(PositionStatus.Closed, hiringManager: bed.Hilal.Id, title: "First");
        Position second = bed.Seed(PositionStatus.Open, title: "Second");
        Position third = bed.Seed(hiringManager: former.Id, title: "Third");
        former.Deactivate(); // a position keeps naming a person who left; the list still shows the name

        ListPositionsResponse list = await ListAsync(bed);

        list.Positions.Select(p => p.Id).ShouldBe([third.Id, second.Id, first.Id]);
        PositionListItem item = list.Positions[2];
        (item.BusinessId, item.Title, item.Unit, item.Status).ShouldBe(("POZ-2026-001", "First", "Engineering", PositionStatus.Closed));
        item.HiringManager.ShouldBe(new StaffMember(bed.Hilal.Id, "Hilal Hiring"));
        list.Positions[1].HiringManager.ShouldBeNull();
        list.Positions[0].HiringManager.ShouldBe(new StaffMember(former.Id, "Fikret Former"));
    }

    [Fact]
    public async Task AC4_an_organization_without_positions_gets_an_empty_list()
    {
        var bed = new PositionTestBed();

        (await ListAsync(bed)).Positions.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC7_a_hiring_manager_lists_only_the_positions_naming_them()
    {
        var bed = new PositionTestBed();
        User other = bed.AddStaff("Oya Other", Role.HiringManager);
        Position mine = bed.Seed(hiringManager: bed.Hilal.Id);
        bed.Seed(hiringManager: other.Id);
        bed.Seed();
        bed.Actor = bed.As(bed.Hilal);

        (await ListAsync(bed)).Positions.Select(p => p.Id).ShouldBe([mine.Id]);
    }

    [Fact]
    public async Task AC7_a_hiring_manager_gets_the_details_of_a_position_naming_them()
    {
        var bed = new PositionTestBed();
        Position mine = bed.Seed(PositionStatus.Open, hiringManager: bed.Hilal.Id);
        bed.Actor = bed.As(bed.Hilal);

        PositionDetails details = await GetAsync(bed, mine.Id);

        details.Id.ShouldBe(mine.Id);
        details.HiringManager.ShouldBe(new StaffMember(bed.Hilal.Id, "Hilal Hiring"));
    }

    [Fact]
    public async Task AC7_any_other_position_answers_not_found_to_a_hiring_manager_exactly_as_an_unknown_id()
    {
        var bed = new PositionTestBed();
        Position others = bed.Seed(hiringManager: bed.AddStaff("Oya Other", Role.HiringManager).Id);
        Position nobodys = bed.Seed();
        bed.Actor = bed.As(bed.Hilal);

        NotFoundException a = await Should.ThrowAsync<NotFoundException>(() => GetAsync(bed, others.Id));
        NotFoundException b = await Should.ThrowAsync<NotFoundException>(() => GetAsync(bed, nobodys.Id));
        NotFoundException c = await Should.ThrowAsync<NotFoundException>(() => GetAsync(bed, Guid.NewGuid()));

        new[] { a.Message, b.Message }.ShouldAllBe(m => m == c.Message);
    }

    [Fact]
    public async Task AC4_the_details_hold_every_field_and_the_version_to_send_back()
    {
        var bed = new PositionTestBed();
        Position position = bed.Seed(PositionStatus.Open, hiringManager: bed.Hilal.Id, postingText: "<script>alert(1)</script>\nLine two");

        PositionDetails details = await GetAsync(bed, position.Id);

        // The criteria are compared on their own (spec 0009): a record compares a list by reference.
        details.Criteria.ShouldBeEmpty();
        IReadOnlyList<CriterionDetails> none = [];
        (details with { Criteria = none }).ShouldBe(new PositionDetails(
            position.Id, "POZ-2026-001", "Backend Developer", "Engineering", new StaffMember(bed.Hilal.Id, "Hilal Hiring"),
            "<script>alert(1)</script>\nLine two", PositionStatus.Open, position.CreatedAt, position.OpenedAt, null, bed.VersionOf(position), none));
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.Employee)]
    public void AC8_the_row_rule_sees_nothing_for_an_administrator_or_an_employee(Role role)
    {
        var bed = new PositionTestBed();
        bed.Actor = bed.As(bed.AddStaff("Ada Admin", role));

        Should.Throw<AccessDeniedException>(() => _ = bed.Visibility.Scope);
    }

    [Fact]
    public void AC7_the_row_rule_scopes_a_hiring_manager_to_themselves_and_HR_to_everything()
    {
        var bed = new PositionTestBed();

        new PositionVisibility(bed.As(bed.Hilal)).Scope.ShouldBe(PositionScope.NamingHiringManager(bed.Hilal.Id));
        new PositionVisibility(bed.As(bed.Specialist)).Scope.ShouldBe(PositionScope.All);
        new PositionVisibility(bed.As(bed.AddStaff("Mert Manager", Role.HrManager))).Scope.ShouldBe(PositionScope.All);
    }

    [Fact]
    public async Task The_picker_lists_the_active_hiring_managers_by_name_only()
    {
        var bed = new PositionTestBed();
        bed.AddStaff("Ayla Active", Role.HiringManager);
        bed.AddStaff("Deniz Former", Role.HiringManager, UserStatus.Deactivated);
        bed.AddStaff("Ilker Invited", Role.HiringManager, UserStatus.Invited);
        bed.AddStaff("Emre Employee", Role.Employee);

        ListHiringManagersResponse picker = await new ListHiringManagersQueryHandler(bed.Store).Handle(new ListHiringManagersQuery(), Ct);

        picker.HiringManagers.Select(m => m.FullName).ShouldBe(["Ayla Active", "Hilal Hiring"]);
        typeof(StaffMember).GetProperties().Select(p => p.Name).ShouldBe(["Id", "FullName"], ignoreOrder: true); // no e-mail
    }
}
