using AnewHr.Domain.Identity;
using Shouldly;

namespace AnewHr.UnitTests.Users;

/// <summary>Spec 0005, Requirements 1, 3, 5, 6: the status of a login and its transitions.</summary>
public sealed class UserLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static User Invited(Role role = Role.Employee) =>
        User.Invite(Guid.NewGuid(), Guid.NewGuid(), " Ines Invited ", " Ines@Acme.test ", role, Now);

    [Fact]
    public void An_added_user_is_invited_without_a_password_and_cannot_sign_in()
    {
        User user = Invited();

        user.Status.ShouldBe(UserStatus.Invited);
        user.PasswordHash.ShouldBeNull();
        user.CanSignIn.ShouldBeFalse();
        user.FullName.ShouldBe("Ines Invited");
        user.Email.ShouldBe("Ines@Acme.test");
        user.NormalizedEmail.ShouldBe("INES@ACME.TEST");
    }

    [Fact]
    public void Setting_the_password_makes_an_invited_user_active()
    {
        User user = Invited();

        user.SetPassword("hash");

        user.Status.ShouldBe(UserStatus.Active);
        user.PasswordHash.ShouldBe("hash");
        user.CanSignIn.ShouldBeTrue();
    }

    [Fact]
    public void Only_an_invited_user_takes_a_password_this_way()
    {
        var active = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada", "ada@acme.test", "old", Role.Admin, Now);
        User deactivated = Invited();
        deactivated.Deactivate();

        Should.Throw<InvalidOperationException>(() => active.SetPassword("new"));
        Should.Throw<InvalidOperationException>(() => deactivated.SetPassword("new"));
        active.PasswordHash.ShouldBe("old");
    }

    [Fact]
    public void A_user_created_with_a_password_is_active()
    {
        var user = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada", "ada@acme.test", "hash", Role.Admin, Now);

        user.Status.ShouldBe(UserStatus.Active);
        user.CanSignIn.ShouldBeTrue();
    }

    [Fact]
    public void Deactivation_stops_sign_in_and_reactivation_restores_the_previous_state()
    {
        var active = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada", "ada@acme.test", "hash", Role.Admin, Now);
        User invited = Invited();

        active.Deactivate();
        invited.Deactivate();

        active.Status.ShouldBe(UserStatus.Deactivated);
        active.CanSignIn.ShouldBeFalse();
        active.Reactivate();
        invited.Reactivate();
        active.Status.ShouldBe(UserStatus.Active);
        active.PasswordHash.ShouldBe("hash");
        invited.Status.ShouldBe(UserStatus.Invited);
    }

    [Fact]
    public void Deactivating_twice_or_reactivating_a_user_who_is_not_deactivated_is_refused()
    {
        User user = Invited();

        Should.Throw<InvalidOperationException>(() => user.Reactivate());
        user.Deactivate();
        Should.Throw<InvalidOperationException>(() => user.Deactivate());
    }

    [Fact]
    public void Role_changes_and_reports_whether_it_was_an_active_administrator()
    {
        var admin = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada", "ada@acme.test", "hash", Role.Admin, Now);

        admin.IsActiveAdministrator.ShouldBeTrue();
        admin.ChangeRole(Role.HrManager);

        admin.Role.ShouldBe(Role.HrManager);
        admin.IsActiveAdministrator.ShouldBeFalse();
        Invited(Role.Admin).IsActiveAdministrator.ShouldBeFalse();
    }
}
