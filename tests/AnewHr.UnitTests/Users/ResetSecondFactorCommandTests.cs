using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Users.Commands.ResetSecondFactor;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using Shouldly;
using static AnewHr.UnitTests.Users.UserManagementTestBed;

namespace AnewHr.UnitTests.Users;

/// <summary>Spec 0007, AC-1, AC-2, AC-4, AC-6: an Administrator resets another user's second factor.</summary>
public sealed class ResetSecondFactorCommandTests
{
    private readonly UserManagementTestBed _bed = new();

    private Task ResetAsync(Guid userId) =>
        new ResetSecondFactorCommandHandler(_bed.Administration, _bed.Store, _bed.Store, _bed.Store, _bed.Store, _bed.Time)
            .Handle(new ResetSecondFactorCommand(userId), Ct);

    private SecondFactor EnrolledFactorOf(User user, bool enabled = true)
    {
        var factor = new SecondFactor(user.Id, user.TenantId, $"k1.{user.FullName}", Start);
        if (enabled)
        {
            factor.TryEnable(100, Start);
        }

        _bed.Store.SecondFactors.Add(factor);
        _bed.Store.RecoveryCodes.Add(new RecoveryCode(Guid.NewGuid(), user.TenantId, user.Id, $"rc-{user.FullName}-1"));
        _bed.Store.RecoveryCodes.Add(new RecoveryCode(Guid.NewGuid(), user.TenantId, user.Id, $"rc-{user.FullName}-2"));
        return factor;
    }

    [Theory]
    [InlineData(UserStatus.Active)]
    [InlineData(UserStatus.Deactivated)]
    public async Task Reset_removes_the_second_factor_and_every_recovery_code_and_is_recorded(UserStatus status)
    {
        User tom = _bed.Add("Tom", status: status);
        User eve = _bed.Add("Eve");
        EnrolledFactorOf(tom);
        EnrolledFactorOf(eve);

        await ResetAsync(tom.Id);

        _bed.Store.SecondFactors.ShouldNotContain(f => f.UserId == tom.Id);
        _bed.Store.RecoveryCodes.ShouldNotContain(c => c.UserId == tom.Id);
        _bed.Store.SecondFactors.ShouldContain(f => f.UserId == eve.Id, "another user's second factor stays");
        _bed.Store.RecoveryCodes.Count(c => c.UserId == eve.Id).ShouldBe(2);
        _bed.Store.OrganizationLocks.ShouldBe([_bed.TenantId]);
        UserChangeRecord record = _bed.Store.ChangeRecords.ShouldHaveSingleItem();
        (record.Kind, record.UserId, record.ActorUserId, record.At, record.OldRole, record.NewRole)
            .ShouldBe((UserChangeKind.SecondFactorReset, tom.Id, _bed.Administrator.Id, Start, (Role?)null, (Role?)null));
    }

    [Fact]
    public async Task A_reset_ends_every_session_of_that_user_only()
    {
        User tom = _bed.Add("Tom", Role.HrManager);
        EnrolledFactorOf(tom);
        Session first = _bed.SessionOf(tom), second = _bed.SessionOf(tom), admins = _bed.SessionOf(_bed.Administrator);

        await ResetAsync(tom.Id);

        first.EndedAt.ShouldBe(Start);
        second.EndedAt.ShouldBe(Start);
        admins.EndedAt.ShouldBeNull();
        _bed.Store.UserLocks.ShouldBe([tom.Id], "a sign-in in flight serializes on the user row before the sessions end (spec 0005, H-1)");
    }

    [Fact]
    public async Task Another_administrator_can_be_reset_and_keeps_the_role()
    {
        User bo = _bed.Add("Bo", Role.Admin);
        EnrolledFactorOf(bo);

        await ResetAsync(bo.Id);

        _bed.Store.SecondFactors.ShouldBeEmpty();
        bo.IsActiveAdministrator.ShouldBeTrue();
    }

    [Fact]
    public async Task Own_second_factor_is_refused()
    {
        EnrolledFactorOf(_bed.Administrator);
        Session own = _bed.SessionOf(_bed.Administrator);

        (await Should.ThrowAsync<ConflictException>(() => ResetAsync(_bed.Administrator.Id))).Code.ShouldBe(ConflictException.SelfChange);

        _bed.Store.SecondFactors.ShouldHaveSingleItem();
        _bed.Store.RecoveryCodes.Count.ShouldBe(2);
        own.EndedAt.ShouldBeNull();
        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_factor_that_is_off_or_pending_is_refused_and_nothing_is_recorded(bool pending)
    {
        User tom = _bed.Add("Tom");
        if (pending)
        {
            EnrolledFactorOf(tom, enabled: false);
        }

        Session session = _bed.SessionOf(tom);

        (await Should.ThrowAsync<ConflictException>(() => ResetAsync(tom.Id))).Code.ShouldBe(ConflictException.SecondFactorOff);

        _bed.Store.SecondFactors.Count.ShouldBe(pending ? 1 : 0);
        _bed.Store.RecoveryCodes.Count.ShouldBe(pending ? 2 : 0);
        session.EndedAt.ShouldBeNull();
        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_administrator_demoted_meanwhile_is_refused()
    {
        // A colleague deactivated the actor a moment ago; their change committed first (spec 0005, AC-8).
        _bed.Add("Bo", Role.Admin);
        User tom = _bed.Add("Tom");
        EnrolledFactorOf(tom);
        Session session = _bed.SessionOf(tom);
        _bed.Administrator.Deactivate();

        await Should.ThrowAsync<AccessDeniedException>(() => ResetAsync(tom.Id));

        _bed.Store.SecondFactors.ShouldHaveSingleItem();
        _bed.Store.RecoveryCodes.Count.ShouldBe(2);
        session.EndedAt.ShouldBeNull();
        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_user_of_another_organization_is_not_found()
    {
        var stranger = new User(Guid.NewGuid(), Guid.NewGuid(), "Stranger", "s@other.test", "hash", Role.Employee, Start);

        await Should.ThrowAsync<NotFoundException>(() => ResetAsync(stranger.Id));

        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_second_reset_of_the_same_user_is_told_it_is_already_off()
    {
        User tom = _bed.Add("Tom");
        EnrolledFactorOf(tom);

        await ResetAsync(tom.Id);
        (await Should.ThrowAsync<ConflictException>(() => ResetAsync(tom.Id))).Code.ShouldBe(ConflictException.SecondFactorOff);

        _bed.Store.ChangeRecords.ShouldHaveSingleItem();
    }
}
