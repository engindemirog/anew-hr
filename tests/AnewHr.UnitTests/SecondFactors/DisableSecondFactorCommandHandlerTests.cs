using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.SecondFactors.Commands.DisableSecondFactor;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>Spec 0004, AC-7: other roles switch it off with a current code; the mandatory roles cannot.</summary>
public sealed class DisableSecondFactorCommandHandlerTests
{
    private static Task Disable(SecondFactorTestBed bed, FakeCurrentUser user, string code) =>
        new DisableSecondFactorCommandHandler(user, bed.Store, bed.Store, bed.Store, bed.Totp, bed.Protector, bed.Time)
            .Handle(new DisableSecondFactorCommand(code), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Current_code_switches_it_off_and_deletes_the_recovery_codes()
    {
        var bed = new SecondFactorTestBed(Role.Employee);
        bed.SwitchOn("0A1B2-C3D4E");

        await Disable(bed, bed.StartSession(SessionStage.Complete), bed.CurrentCode);

        bed.Store.SecondFactors.ShouldBeEmpty();
        bed.Store.RecoveryCodes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Wrong_code_leaves_it_on()
    {
        var bed = new SecondFactorTestBed(Role.Employee);
        bed.SwitchOn();

        (await Should.ThrowAsync<AuthenticationFailedException>(() => Disable(bed, bed.StartSession(SessionStage.Complete), "000000")))
            .Code.ShouldBe(AuthenticationFailedException.InvalidCode);

        bed.Store.SecondFactors.ShouldHaveSingleItem().IsEnabled.ShouldBeTrue();
        bed.Store.Throttles.ShouldHaveSingleItem().ConsecutiveFailures.ShouldBe(1);
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.HrManager)]
    public async Task Mandatory_role_cannot_switch_it_off(Role role)
    {
        var bed = new SecondFactorTestBed(role);
        bed.SwitchOn();

        (await Should.ThrowAsync<ConflictException>(() => Disable(bed, bed.StartSession(SessionStage.Complete), bed.CurrentCode)))
            .Code.ShouldBe(ConflictException.SecondFactorMandatory);

        bed.Store.SecondFactors.ShouldHaveSingleItem().IsEnabled.ShouldBeTrue();
    }

    [Fact]
    public async Task Nothing_to_switch_off_when_it_is_off()
    {
        var bed = new SecondFactorTestBed(Role.Employee);

        (await Should.ThrowAsync<ConflictException>(() => Disable(bed, bed.StartSession(SessionStage.Complete), bed.CurrentCode)))
            .Code.ShouldBe(ConflictException.SecondFactorOff);
    }
}
