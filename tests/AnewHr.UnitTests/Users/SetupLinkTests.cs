using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using Shouldly;

namespace AnewHr.UnitTests.Users;

/// <summary>Spec 0005, Requirement 3 and AC-4: the reference model of a setup link; the SQL mirrors it.</summary>
public sealed class SetupLinkTests
{
    private static readonly DateTimeOffset Issued = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static SetupLink Link() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "hash", Issued);

    [Fact]
    public void A_link_works_once()
    {
        SetupLink link = Link();

        link.TryUse(Issued.AddHours(1)).ShouldBeTrue();
        link.TryUse(Issued.AddHours(2)).ShouldBeFalse();
    }

    [Fact]
    public void A_link_works_just_under_72_hours_and_not_at_72()
    {
        Link().TryUse(Issued + SetupLink.Lifetime - TimeSpan.FromSeconds(1)).ShouldBeTrue();
        Link().TryUse(Issued + SetupLink.Lifetime).ShouldBeFalse();
    }

    [Fact]
    public void A_replaced_link_no_longer_works()
    {
        SetupLink link = Link();

        link.Replace(Issued.AddMinutes(5));

        link.TryUse(Issued.AddMinutes(6)).ShouldBeFalse();
    }

    [Fact]
    public void A_change_record_has_no_way_to_change_after_it_is_made()
    {
        typeof(UserChangeRecord).GetProperties().ShouldAllBe(p => p.SetMethod == null);
        typeof(UserChangeRecord).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .ShouldBeEmpty();
    }
}
