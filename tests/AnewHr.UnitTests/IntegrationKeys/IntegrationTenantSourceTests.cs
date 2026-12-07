using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using AnewHr.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.UnitTests.IntegrationKeys;

/// <summary>
/// Spec 0023, AC-5 (fix round 1, review L-3): the tenant every query is limited to is the verified integration key's
/// whenever there is one — a staff principal on the same request never wins over it — and the signed-in person's
/// otherwise. Nothing the request sends is a source.
/// </summary>
public sealed class IntegrationTenantSourceTests
{
    private static readonly Guid PersonTenant = Guid.CreateVersion7();
    private static readonly Guid KeyTenant = Guid.CreateVersion7();

    private static AnewHrDbContext Context(ICurrentUser user, IIntegrationCaller? caller) =>
        new(new DbContextOptionsBuilder<AnewHrDbContext>().UseNpgsql("Host=unused.invalid").Options, user, caller);

    private static IntegrationCaller Verified()
    {
        var caller = new IntegrationCaller();
        caller.Verified(Guid.CreateVersion7(), KeyTenant);
        return caller;
    }

    [Fact]
    public void L3_the_verified_key_s_organization_wins_over_a_signed_in_person_s()
    {
        using AnewHrDbContext context = Context(FakeCurrentUser.As(Role.Admin, PersonTenant), Verified());

        context.CurrentTenantId.ShouldBe(KeyTenant);
    }

    [Fact]
    public void L3_the_verified_key_s_organization_with_nobody_signed_in()
    {
        using AnewHrDbContext context = Context(FakeCurrentUser.Nobody, Verified());

        context.CurrentTenantId.ShouldBe(KeyTenant);
    }

    [Fact]
    public void L3_without_a_verified_key_the_signed_in_person_s_organization()
    {
        using AnewHrDbContext unverified = Context(FakeCurrentUser.As(Role.Admin, PersonTenant), new IntegrationCaller());
        using AnewHrDbContext none = Context(FakeCurrentUser.As(Role.Admin, PersonTenant), null);

        unverified.CurrentTenantId.ShouldBe(PersonTenant);
        none.CurrentTenantId.ShouldBe(PersonTenant);
    }

    [Fact]
    public void L3_nobody_and_no_key_is_no_organization()
    {
        using AnewHrDbContext context = Context(FakeCurrentUser.Nobody, new IntegrationCaller());

        context.CurrentTenantId.ShouldBeNull();
    }
}
