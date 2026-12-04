using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Users.Commands.ChangeRole;
using AnewHr.Application.Features.Users.Commands.DeactivateUser;
using AnewHr.Application.Features.Users.Commands.ReactivateUser;
using AnewHr.Application.Features.Users.Queries.GetUser;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using Shouldly;
using static AnewHr.UnitTests.Users.UserManagementTestBed;

namespace AnewHr.UnitTests.Users;

/// <summary>Spec 0005, AC-6, AC-7, AC-8, AC-10: role changes, deactivation and reactivation.</summary>
public sealed class UserLifecycleCommandTests
{
    private readonly UserManagementTestBed _bed = new();

    private Task ChangeRoleAsync(Guid userId, Role role) =>
        new ChangeRoleCommandHandler(_bed.Administration, _bed.Store, _bed.Store, _bed.Store, _bed.Time).Handle(new ChangeRoleCommand(userId, role), Ct);

    private Task DeactivateAsync(Guid userId) =>
        new DeactivateUserCommandHandler(_bed.Administration, _bed.Store, _bed.Store, _bed.Store, _bed.Store, _bed.Time).Handle(new DeactivateUserCommand(userId), Ct);

    private Task<ReactivateUserResponse> ReactivateAsync(Guid userId) =>
        new ReactivateUserCommandHandler(_bed.Administration, _bed.Store, _bed.Store, _bed.Store, _bed.Time).Handle(new ReactivateUserCommand(userId), Ct);

    [Fact]
    public async Task A_role_change_ends_every_session_of_that_user_only_and_is_recorded()
    {
        User tom = _bed.Add("Tom");
        Session first = _bed.SessionOf(tom), second = _bed.SessionOf(tom), admins = _bed.SessionOf(_bed.Administrator);

        await ChangeRoleAsync(tom.Id, Role.HiringManager);

        tom.Role.ShouldBe(Role.HiringManager);
        first.EndedAt.ShouldBe(Start);
        second.EndedAt.ShouldBe(Start);
        admins.EndedAt.ShouldBeNull();
        _bed.Store.OrganizationLocks.ShouldBe([_bed.TenantId]);
        _bed.Store.UserLocks.ShouldBe([tom.Id]); // a sign-in in flight serializes on it (review round 2, L-1)
        UserChangeRecord record = _bed.Store.ChangeRecords.ShouldHaveSingleItem();
        (record.Kind, record.UserId, record.ActorUserId, record.OldRole, record.NewRole)
            .ShouldBe((UserChangeKind.RoleChanged, tom.Id, _bed.Administrator.Id, Role.Employee, Role.HiringManager));
    }

    [Fact]
    public async Task An_invited_users_role_changes_too()
    {
        User rita = _bed.Add("Rita", status: UserStatus.Invited);

        await ChangeRoleAsync(rita.Id, Role.HrManager);

        rita.Role.ShouldBe(Role.HrManager);
    }

    [Fact]
    public async Task The_same_role_changes_nothing()
    {
        User tom = _bed.Add("Tom");
        Session session = _bed.SessionOf(tom);

        await ChangeRoleAsync(tom.Id, Role.Employee);

        session.EndedAt.ShouldBeNull();
        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deactivated_users_role_does_not_change()
    {
        User tom = _bed.Add("Tom", status: UserStatus.Deactivated);

        (await Should.ThrowAsync<ConflictException>(() => ChangeRoleAsync(tom.Id, Role.HrManager))).Code.ShouldBe(ConflictException.Deactivated);
    }

    [Fact]
    public async Task Administrators_cannot_change_their_own_role_or_deactivate_themselves()
    {
        Guid self = _bed.Administrator.Id;
        _bed.Add("Bo", Role.Admin);

        (await Should.ThrowAsync<ConflictException>(() => ChangeRoleAsync(self, Role.Employee))).Code.ShouldBe(ConflictException.SelfChange);
        (await Should.ThrowAsync<ConflictException>(() => DeactivateAsync(self))).Code.ShouldBe(ConflictException.SelfChange);
        _bed.Administrator.IsActiveAdministrator.ShouldBeTrue();
    }

    [Fact]
    public async Task The_last_active_administrator_is_neither_demoted_nor_deactivated()
    {
        // The actor was deactivated by a colleague a moment ago, whose change committed first (AC-8):
        // the colleague is now the only active Administrator.
        User bo = _bed.Add("Bo", Role.Admin);
        _bed.Administrator.Deactivate();
        _bed.Add("Off", Role.Admin, UserStatus.Deactivated);
        _bed.Add("Inv", Role.Admin, UserStatus.Invited);

        (await Should.ThrowAsync<ConflictException>(() => ChangeRoleAsync(bo.Id, Role.Employee))).Code.ShouldBe(ConflictException.LastAdministrator);
        (await Should.ThrowAsync<ConflictException>(() => DeactivateAsync(bo.Id))).Code.ShouldBe(ConflictException.LastAdministrator);
        bo.IsActiveAdministrator.ShouldBeTrue();
        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_actor_who_is_no_longer_an_active_administrator_is_refused()
    {
        User bo = _bed.Add("Bo", Role.Admin);
        User tom = _bed.Add("Tom");
        _bed.Administrator.ChangeRole(Role.Employee); // committed by Bo a moment ago; the access token still says Admin

        await Should.ThrowAsync<AccessDeniedException>(() => ChangeRoleAsync(tom.Id, Role.HrManager));
        await Should.ThrowAsync<AccessDeniedException>(() => DeactivateAsync(tom.Id));
        tom.Role.ShouldBe(Role.Employee);
        tom.Status.ShouldBe(UserStatus.Active);
        bo.IsActiveAdministrator.ShouldBeTrue();
    }

    [Fact]
    public async Task Another_administrator_can_be_demoted_while_one_remains()
    {
        User bo = _bed.Add("Bo", Role.Admin);

        await ChangeRoleAsync(bo.Id, Role.HrManager);

        bo.Role.ShouldBe(Role.HrManager);
    }

    [Fact]
    public async Task Deactivation_ends_every_session_cancels_the_links_and_is_recorded()
    {
        User rita = _bed.Add("Rita", status: UserStatus.Invited);
        var link = new SetupLink(Guid.NewGuid(), _bed.TenantId, rita.Id, "hash", Start);
        _bed.Store.SetupLinks.Add(link);
        Session session = _bed.SessionOf(rita);

        await DeactivateAsync(rita.Id);

        rita.Status.ShouldBe(UserStatus.Deactivated);
        session.EndedAt.ShouldBe(Start);
        link.ReplacedAt.ShouldBe(Start);
        _bed.Store.OrganizationLocks.ShouldBe([_bed.TenantId]);
        _bed.Store.UserLocks.ShouldBe([rita.Id]); // a sign-in in flight serializes on it (review round 2, L-1)
        _bed.Store.ChangeRecords.ShouldHaveSingleItem().Kind.ShouldBe(UserChangeKind.Deactivated);
    }

    [Fact]
    public async Task A_deactivated_user_is_not_deactivated_again()
    {
        User tom = _bed.Add("Tom", status: UserStatus.Deactivated);

        (await Should.ThrowAsync<ConflictException>(() => DeactivateAsync(tom.Id))).Code.ShouldBe(ConflictException.Deactivated);
    }

    [Fact]
    public async Task Reactivation_restores_the_password_or_returns_to_invited_and_is_recorded()
    {
        User tom = _bed.Add("Tom", status: UserStatus.Deactivated);
        User rita = _bed.Add("Rita", status: UserStatus.Invited);
        rita.Deactivate();

        (await ReactivateAsync(tom.Id)).Status.ShouldBe(UserStatus.Active);
        (await ReactivateAsync(rita.Id)).Status.ShouldBe(UserStatus.Invited);
        tom.CanSignIn.ShouldBeTrue();
        _bed.Store.ChangeRecords.Select(r => r.Kind).ShouldBe([UserChangeKind.Reactivated, UserChangeKind.Reactivated]);
    }

    [Fact]
    public async Task Reactivation_takes_the_organization_lock_and_replaces_an_unused_link()
    {
        // Review round 1, L-1: a link left from before the deactivation does not work again.
        User rita = _bed.Add("Rita", status: UserStatus.Invited);
        rita.Deactivate();
        var link = new SetupLink(Guid.NewGuid(), _bed.TenantId, rita.Id, "hash", Start);
        _bed.Store.SetupLinks.Add(link);

        await ReactivateAsync(rita.Id);

        link.ReplacedAt.ShouldBe(Start);
        _bed.Store.OrganizationLocks.ShouldBe([_bed.TenantId]);
    }

    [Fact]
    public async Task Only_a_deactivated_user_is_reactivated()
    {
        User tom = _bed.Add("Tom");

        (await Should.ThrowAsync<ConflictException>(() => ReactivateAsync(tom.Id))).Code.ShouldBe(ConflictException.NotDeactivated);
    }

    [Fact]
    public async Task An_unknown_user_is_not_found_by_every_action()
    {
        Guid unknown = Guid.NewGuid();

        await Should.ThrowAsync<NotFoundException>(() => ChangeRoleAsync(unknown, Role.HrManager));
        await Should.ThrowAsync<NotFoundException>(() => DeactivateAsync(unknown));
        await Should.ThrowAsync<NotFoundException>(() => ReactivateAsync(unknown));
        await Should.ThrowAsync<NotFoundException>(() => new GetUserQueryHandler(_bed.Administration, _bed.Store).Handle(new GetUserQuery(unknown), Ct));
    }

    [Fact]
    public async Task User_details_say_whether_it_is_the_administrator_themselves()
    {
        User tom = _bed.Add("Tom");

        (await new GetUserQueryHandler(_bed.Administration, _bed.Store).Handle(new GetUserQuery(_bed.Administrator.Id), Ct)).IsSelf.ShouldBeTrue();
        UserDetails details = await new GetUserQueryHandler(_bed.Administration, _bed.Store).Handle(new GetUserQuery(tom.Id), Ct);
        details.ShouldBe(new UserDetails(tom.Id, "Tom", "tom@acme.test", Role.Employee, UserStatus.Active, IsSelf: false, SecondFactorOn: false, SecondFactorRequired: false));
    }

    [Fact]
    public async Task User_details_show_whether_the_second_factor_is_on_and_whether_it_is_required()
    {
        // Spec 0007, AC-7: on only once enrolment completed; required for Administrators and HR Managers.
        User tom = _bed.Add("Tom");
        User hana = _bed.Add("Hana", Role.HrManager);
        User pia = _bed.Add("Pia");
        var enabled = new SecondFactor(tom.Id, _bed.TenantId, "k1.tom", Start);
        enabled.TryEnable(100, Start);
        _bed.Store.SecondFactors.Add(enabled);
        _bed.Store.SecondFactors.Add(new SecondFactor(pia.Id, _bed.TenantId, "k1.pia", Start)); // pending: off

        async Task<(bool On, bool Required)> StateOf(User user)
        {
            UserDetails details = await new GetUserQueryHandler(_bed.Administration, _bed.Store).Handle(new GetUserQuery(user.Id), Ct);
            return (details.SecondFactorOn, details.SecondFactorRequired);
        }

        (await StateOf(tom)).ShouldBe((true, false));
        (await StateOf(hana)).ShouldBe((false, true));
        (await StateOf(pia)).ShouldBe((false, false));
        (await StateOf(_bed.Administrator)).ShouldBe((false, true));
    }
}
