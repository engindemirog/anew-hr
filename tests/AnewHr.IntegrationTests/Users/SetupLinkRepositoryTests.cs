using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>Spec 0005, AC-4: each condition of the single-use statement, proven on PostgreSQL one at a time.</summary>
[Trait("Category", "Integration")]
public sealed class SetupLinkRepositoryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Issued = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<SetupLink?> TryUseAsync(PersistenceBed bed, string hash, DateTimeOffset now)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISetupLinkDirectory>().TryUseAsync(hash, now, Ct);
    }

    private static async Task<(User User, SetupLink Link)> InvitedWithLinkAsync(PersistenceBed bed, UserStatus status = UserStatus.Invited)
    {
        User user = bed.NewUser($"{Guid.NewGuid():N}@acme.test", status: status);
        var link = new SetupLink(Guid.CreateVersion7(), user.TenantId, user.Id, $"{Guid.NewGuid():N}", Issued);
        await bed.StoreAsync(user, link);
        return (user, link);
    }

    [Fact]
    public async Task A_link_is_used_once()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        (_, SetupLink link) = await InvitedWithLinkAsync(bed);

        (await TryUseAsync(bed, link.TokenHash, Issued.AddHours(1))).ShouldNotBeNull().UserId.ShouldBe(link.UserId);
        (await TryUseAsync(bed, link.TokenHash, Issued.AddHours(2))).ShouldBeNull();
    }

    [Fact]
    public async Task A_link_just_under_72_hours_old_works_and_one_at_72_hours_does_not()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        (_, SetupLink fresh) = await InvitedWithLinkAsync(bed);
        (_, SetupLink stale) = await InvitedWithLinkAsync(bed);

        (await TryUseAsync(bed, fresh.TokenHash, Issued + SetupLink.Lifetime - TimeSpan.FromSeconds(1))).ShouldNotBeNull();
        (await TryUseAsync(bed, stale.TokenHash, Issued + SetupLink.Lifetime)).ShouldBeNull();
    }

    [Fact]
    public async Task A_replaced_link_no_longer_works()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        (User user, SetupLink link) = await InvitedWithLinkAsync(bed);
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISetupLinkRepository>().ReplaceUnusedAsync(user.Id, Issued.AddMinutes(1), Ct);
        }

        (await TryUseAsync(bed, link.TokenHash, Issued.AddMinutes(2))).ShouldBeNull();
    }

    [Fact]
    public async Task A_link_of_a_user_who_is_no_longer_invited_does_not_work()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        (_, SetupLink deactivated) = await InvitedWithLinkAsync(bed, UserStatus.Deactivated);
        (_, SetupLink active) = await InvitedWithLinkAsync(bed, UserStatus.Active);

        (await TryUseAsync(bed, deactivated.TokenHash, Issued.AddHours(1))).ShouldBeNull();
        (await TryUseAsync(bed, active.TokenHash, Issued.AddHours(1))).ShouldBeNull();
        (await bed.ReadAsync(c => c.SetupLinks.IgnoreQueryFilters().CountAsync(l => l.UsedAt != null, Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Parallel_use_of_one_link_succeeds_once()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        (_, SetupLink link) = await InvitedWithLinkAsync(bed);

        SetupLink?[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => TryUseAsync(bed, link.TokenHash, Issued.AddHours(1))));

        results.Count(r => r is not null).ShouldBe(1);
    }
}
