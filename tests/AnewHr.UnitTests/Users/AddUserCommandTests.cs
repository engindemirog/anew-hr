using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Users;
using AnewHr.Application.Features.Users.Commands.AddUser;
using AnewHr.Application.Features.Users.Commands.IssueSetupLink;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using Shouldly;
using static AnewHr.UnitTests.Users.UserManagementTestBed;

namespace AnewHr.UnitTests.Users;

/// <summary>Spec 0005, AC-1, AC-2, AC-10, AC-11: adding a user and issuing setup links.</summary>
public sealed class AddUserCommandTests
{
    private readonly UserManagementTestBed _bed = new();

    private Task<IssuedSetupLink> AddAsync(string name, string email, Role role = Role.HrSpecialist) =>
        new AddUserCommandHandler(_bed.Administration, _bed.Store, _bed.Store, _bed.Store, _bed.Tokens, _bed.Store, _bed.Time)
            .Handle(new AddUserCommand(name, email, role), Ct);

    private Task<IssuedSetupLink> IssueAsync(Guid userId) =>
        new IssueSetupLinkCommandHandler(_bed.Administration, _bed.Store, _bed.Store, _bed.Tokens, _bed.Store, _bed.Time)
            .Handle(new IssueSetupLinkCommand(userId), Ct);

    [Fact]
    public async Task Adding_creates_an_invited_user_and_shows_the_link_once()
    {
        IssuedSetupLink issued = await AddAsync("  Rita Recruiter ", " rita@acme.test", Role.HrSpecialist);

        User rita = _bed.Store.Users.Single(u => u.Id == issued.UserId);
        rita.Status.ShouldBe(UserStatus.Invited);
        rita.Role.ShouldBe(Role.HrSpecialist);
        rita.FullName.ShouldBe("Rita Recruiter");
        rita.TenantId.ShouldBe(_bed.TenantId);
        rita.PasswordHash.ShouldBeNull();
        SetupLink link = _bed.Store.SetupLinks.ShouldHaveSingleItem();
        link.TokenHash.ShouldBe(_bed.Tokens.HashOf(issued.Token));
        link.TokenHash.ShouldNotContain(issued.Token);
        issued.ValidUntil.ShouldBe(Start + SetupLink.Lifetime);
        issued.ToString().ShouldNotContain(issued.Token);
        _bed.Store.ChangeRecords.Select(r => r.Kind).ShouldBe([UserChangeKind.UserAdded, UserChangeKind.SetupLinkIssued]);
        _bed.Store.ChangeRecords.ShouldAllBe(r => r.ActorUserId == _bed.Administrator.Id && r.UserId == rita.Id && r.At == Start);
        _bed.Store.ChangeRecords[0].NewRole.ShouldBe(Role.HrSpecialist);
    }

    [Fact]
    public async Task An_email_used_by_any_user_is_refused_ignoring_case_and_spaces_and_nothing_is_created()
    {
        _bed.Store.Users.Add(new User(Guid.NewGuid(), Guid.NewGuid(), "Elsewhere", "bo@other.test", "h", Role.Admin, Start));

        (await Should.ThrowAsync<ConflictException>(() => AddAsync("Ada Two", "  ADA@acme.TEST "))).Code.ShouldBe(ConflictException.EmailTaken);
        (await Should.ThrowAsync<ConflictException>(() => AddAsync("Bo", "Bo@Other.test"))).Code.ShouldBe(ConflictException.EmailTaken);
        _bed.Store.Users.Count.ShouldBe(2);
        _bed.Store.SetupLinks.ShouldBeEmpty();
        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_parallel_addition_that_wins_the_unique_index_answers_email_taken()
    {
        _bed.Store.CollideOnNextSave = true;

        (await Should.ThrowAsync<ConflictException>(() => AddAsync("Rita", "rita@acme.test"))).Code.ShouldBe(ConflictException.EmailTaken);
    }

    [Theory]
    [InlineData("", "rita@acme.test", "FullName", "validation.required")]
    [InlineData("   ", "rita@acme.test", "FullName", "validation.required")]
    [InlineData("x101", "rita@acme.test", "FullName", "validation.too-long")]
    [InlineData("Rita", "", "Email", "validation.required")]
    [InlineData("Rita", "rita.acme.test", "Email", "validation.email")]
    [InlineData("Rita", "rita@acme", "Email", "validation.email")]
    public void Invalid_input_is_refused_at_its_field(string name, string email, string field, string code)
    {
        string fullName = name == "x101" ? new string('x', 101) : name;

        var result = new AddUserCommandValidator().Validate(new AddUserCommand(fullName, email, Role.Employee));

        result.Errors.ShouldContain(e => e.PropertyName == field && e.ErrorMessage == code);
    }

    [Fact]
    public void A_100_character_name_and_a_known_role_are_accepted()
    {
        new AddUserCommandValidator().Validate(new AddUserCommand(new string('x', 100), "rita@acme.test", Role.HiringManager)).IsValid.ShouldBeTrue();
        new AddUserCommandValidator().Validate(new AddUserCommand("Rita", "rita@acme.test", (Role)99)).IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task A_new_link_replaces_the_previous_one_and_is_recorded()
    {
        IssuedSetupLink first = await AddAsync("Rita", "rita@acme.test");
        _bed.Time.Advance(TimeSpan.FromHours(1));

        IssuedSetupLink second = await IssueAsync(first.UserId);

        second.Token.ShouldNotBe(first.Token);
        _bed.Store.SetupLinks.Single(l => l.TokenHash == _bed.Tokens.HashOf(first.Token)).ReplacedAt.ShouldBe(Start.AddHours(1));
        _bed.Store.SetupLinks.Single(l => l.TokenHash == _bed.Tokens.HashOf(second.Token)).ReplacedAt.ShouldBeNull();
        _bed.Store.ChangeRecords.Count(r => r.Kind == UserChangeKind.SetupLinkIssued).ShouldBe(2);
    }

    [Fact]
    public async Task A_link_is_issued_under_the_organization_lock()
    {
        // Review round 1, L-1: parallel issues and a deactivation of the same user serialize on it.
        IssuedSetupLink first = await AddAsync("Rita", "rita@acme.test");
        _bed.Store.OrganizationLocks.Clear();

        await IssueAsync(first.UserId);

        _bed.Store.OrganizationLocks.ShouldBe([_bed.TenantId]);
    }

    [Theory]
    [InlineData(UserStatus.Active)]
    [InlineData(UserStatus.Deactivated)]
    public async Task A_link_is_issued_only_for_an_invited_user(UserStatus status)
    {
        User user = _bed.Add("Tom", status: status);

        (await Should.ThrowAsync<ConflictException>(() => IssueAsync(user.Id))).Code.ShouldBe(ConflictException.NotInvited);
        _bed.Store.SetupLinks.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_user_is_not_found()
    {
        await Should.ThrowAsync<NotFoundException>(() => IssueAsync(Guid.NewGuid()));
    }
}
