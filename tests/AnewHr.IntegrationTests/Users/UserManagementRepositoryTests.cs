using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>
/// Spec 0005, AC-6, AC-7, AC-8, AC-10: ending a user's sessions, the organization lock, and the
/// append-only record, each proven on PostgreSQL by itself.
/// </summary>
[Trait("Category", "Integration")]
public sealed class UserManagementRepositoryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ending_a_users_sessions_ends_every_live_one_and_no_one_elses()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User target = bed.NewUser("tom@acme.test");
        User other = bed.NewUser("olga@acme.test");
        var now = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero); // whole seconds: PostgreSQL keeps microseconds, .NET ticks
        var ended = new Session(Guid.CreateVersion7(), target.TenantId, target.Id, "h-ended", now);
        ended.End(now.AddMinutes(-5));
        await bed.StoreAsync(
            target,
            other,
            ended,
            new Session(Guid.CreateVersion7(), target.TenantId, target.Id, "h-1", now),
            new Session(Guid.CreateVersion7(), target.TenantId, target.Id, "h-2", now),
            new Session(Guid.CreateVersion7(), other.TenantId, other.Id, "h-3", now));

        int count;
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            count = await scope.ServiceProvider.GetRequiredService<ISessionRepository>().EndAllForUserAsync(target.Id, now, Ct);
        }

        count.ShouldBe(2);
        List<Session> sessions = await bed.ReadAsync(c => c.Sessions.AsNoTracking().ToListAsync(Ct));
        sessions.Where(s => s.UserId == target.Id).ShouldAllBe(s => s.EndedAt != null);
        sessions.Single(s => s.CurrentTokenHash == "h-ended").EndedAt.ShouldBe(now.AddMinutes(-5)); // already ended: untouched
        sessions.Single(s => s.UserId == other.Id).EndedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Another_active_administrator_counts_only_active_administrators_other_than_the_user()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        await bed.StoreAsync(
            bed.NewUser("inv@acme.test", Role.Admin, UserStatus.Invited),
            bed.NewUser("off@acme.test", Role.Admin, UserStatus.Deactivated),
            bed.NewUser("hr@acme.test", Role.HrManager));

        using IServiceScope scope = bed.Services.CreateScope();
        IAdministratorGuard guard = scope.ServiceProvider.GetRequiredService<IAdministratorGuard>();
        (await guard.HasAnotherActiveAdministratorAsync(bed.Administrator.Id, Ct)).ShouldBeFalse();

        User second = bed.NewUser("bo@acme.test", Role.Admin);
        await bed.StoreAsync(second);
        (await guard.HasAnotherActiveAdministratorAsync(bed.Administrator.Id, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task The_organization_lock_makes_a_second_transaction_wait_for_the_first()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Guid tenantId = bed.Administrator.TenantId;
        using IServiceScope first = bed.Services.CreateScope();
        using IServiceScope second = bed.Services.CreateScope();
        AnewHrDbContext firstContext = first.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        AnewHrDbContext secondContext = second.ServiceProvider.GetRequiredService<AnewHrDbContext>();

        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync(Ct);
        await first.ServiceProvider.GetRequiredService<IAdministratorGuard>().LockOrganizationAsync(tenantId, Ct);

        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync(Ct);
        Task waiting = second.ServiceProvider.GetRequiredService<IAdministratorGuard>().LockOrganizationAsync(tenantId, Ct);
        await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromMilliseconds(500), Ct));
        waiting.IsCompleted.ShouldBeFalse("the second lock must wait while the first transaction holds it");

        await firstTransaction.CommitAsync(Ct);
        await waiting.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await secondTransaction.CommitAsync(Ct);
    }

    [Fact]
    public async Task The_organization_lock_is_refused_outside_a_transaction()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        using IServiceScope scope = bed.Services.CreateScope();

        await Should.ThrowAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IAdministratorGuard>().LockOrganizationAsync(bed.Administrator.TenantId, Ct));
    }

    [Fact]
    public async Task Change_records_cannot_be_updated_deleted_or_truncated()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        var record = new UserChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, admin.Id, UserChangeKind.RoleChanged, DateTimeOffset.UtcNow, Role.Admin, Role.Admin);
        await bed.StoreAsync(record);

        foreach (string sql in new[]
        {
            "UPDATE user_change_records SET kind = 'Deactivated'",
            "DELETE FROM user_change_records",
            "TRUNCATE user_change_records",
        })
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync(sql, Ct)));
            refused.MessageText.ShouldContain("append-only");
        }

        UserChangeRecord kept = await bed.ReadAsync(c => c.UserChangeRecords.AsNoTracking().SingleAsync(Ct));
        kept.Kind.ShouldBe(UserChangeKind.RoleChanged);
        kept.ActorUserId.ShouldBe(admin.Id);
        kept.OldRole.ShouldBe(Role.Admin);
    }
}
