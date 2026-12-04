using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Positions;

/// <summary>
/// Spec 0008, AC-1, AC-2, AC-5, AC-7, AC-9 at the repository level, each proven on PostgreSQL by itself
/// (Known traps: a race test is paired with a deterministic one): the number counter, the row version,
/// the tenant filter and row rule, and the append-only record.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PositionPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeSpan Waits = TimeSpan.FromMilliseconds(750);

    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static Position NewPosition(PersistenceBed bed, int number, Guid? tenantId = null, Guid? hiringManager = null) =>
        Position.Create(Guid.CreateVersion7(), tenantId ?? bed.Administrator.TenantId, 2026, number, $"Position {number}", "Engineering", hiringManager, "We are hiring.", bed.Administrator.Id, Now.AddMinutes(number));

    private static async Task<int> NextInOwnTransactionAsync(PersistenceBed bed, Guid tenantId, int year, bool commit = true)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(Ct);
        int number = await scope.ServiceProvider.GetRequiredService<IPositionNumberAllocator>().NextAsync(tenantId, year, Ct);
        if (commit)
        {
            await transaction.CommitAsync(Ct);
        }

        return number;
    }

    /// <summary>Sessions of this installation's database waiting for a lock right now (the race was hit).</summary>
    internal static async Task<int> LockWaitersAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a ON a.pid = l.pid WHERE NOT l.granted AND a.datname = current_database()",
            connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task The_model_has_no_change_without_a_migration()
    {
        // The snapshot is regenerated, never merged by hand (plan 0008, step 3): the model and the migrations agree.
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());

        (await bed.ReadAsync(c => Task.FromResult(c.Database.HasPendingModelChanges()))).ShouldBeFalse();
    }

    [Fact]
    public async Task AC1_numbers_start_at_one_per_organization_and_year_and_count_up()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Guid acme = bed.Administrator.TenantId;
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");

        (await NextInOwnTransactionAsync(bed, acme, 2026)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme, 2026)).ShouldBe(2);
        (await NextInOwnTransactionAsync(bed, acme, 2027)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, globex.Id, 2026)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme, 2026)).ShouldBe(3);

        // Raw SQL passes no query filter: each counter row carries the tenant it was written for (Known traps).
        List<(Guid TenantId, int Year, int LastNumber)> counters = [];
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("SELECT tenant_id, year, last_number FROM position_number_counters", connection);
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                counters.Add((reader.GetGuid(0), reader.GetInt32(1), reader.GetInt32(2)));
            }
        }

        counters.OrderBy(r => r.TenantId == acme ? 0 : 1).ThenBy(r => r.Year).ShouldBe([(acme, 2026, 3), (acme, 2027, 1), (globex.Id, 2026, 1)]);
    }

    [Fact]
    public async Task AC2_a_rolled_back_creation_gives_its_number_back()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Guid acme = bed.Administrator.TenantId;

        (await NextInOwnTransactionAsync(bed, acme, 2026, commit: false)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme, 2026)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme, 2026, commit: false)).ShouldBe(2);
        (await NextInOwnTransactionAsync(bed, acme, 2026)).ShouldBe(2);
    }

    [Fact]
    public async Task AC2_a_number_is_only_taken_inside_a_transaction()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        using IServiceScope scope = bed.Services.CreateScope();

        await Should.ThrowAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IPositionNumberAllocator>().NextAsync(bed.Administrator.TenantId, 2026, Ct));
    }

    [Fact]
    public async Task AC2_a_second_creator_waits_for_the_counter_the_first_holds_then_takes_the_next_number()
    {
        // Deterministic: the first transaction took number 1 and holds the counter row; the second waits for it.
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Guid acme = bed.Administrator.TenantId;
        using IServiceScope first = bed.Services.CreateScope();
        AnewHrDbContext firstContext = first.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction firstTransaction = await firstContext.Database.BeginTransactionAsync(Ct);
        (await first.ServiceProvider.GetRequiredService<IPositionNumberAllocator>().NextAsync(acme, 2026, Ct)).ShouldBe(1);

        Task<int> second = NextInOwnTransactionAsync(bed, acme, 2026);
        await Task.WhenAny(second, Task.Delay(Waits, Ct));
        second.IsCompleted.ShouldBeFalse("the second creator must wait for the counter row the first holds");
        (await LockWaitersAsync(connectionString)).ShouldBe(1);

        await firstTransaction.CommitAsync(Ct);
        (await second.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBe(2);
    }

    [Fact]
    public async Task AC2_the_business_id_is_unique_in_the_organization_behind_the_counter()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        await bed.StoreAsync(NewPosition(bed, 1));
        await bed.StoreAsync(NewPosition(bed, 1, tenantId: globex.Id)); // another organization: its own POZ-2026-001

        DbUpdateException collision = await Should.ThrowAsync<DbUpdateException>(() => bed.StoreAsync(NewPosition(bed, 1)));

        collision.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task AC5_a_save_based_on_an_older_version_changes_nothing_and_is_refused()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position stored = NewPosition(bed, 1);
        await bed.StoreAsync(stored);

        using IServiceScope mine = bed.Services.CreateScope();
        IPositionRepository myPositions = mine.ServiceProvider.GetRequiredService<IPositionRepository>();
        Position loaded = (await myPositions.FindAsync(stored.Id, PositionScope.All, Ct))!;
        uint version = myPositions.VersionOf(loaded);
        version.ShouldNotBe(0u);

        using (IServiceScope theirs = bed.Services.CreateScope())
        {
            IPositionRepository theirPositions = theirs.ServiceProvider.GetRequiredService<IPositionRepository>();
            Position their = (await theirPositions.FindAsync(stored.Id, PositionScope.All, Ct))!;
            their.Edit("Their title", "Their unit", null, "Their text");
            await theirs.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            theirPositions.VersionOf(their).ShouldNotBe(version); // every saved change gives a new version
        }

        loaded.Edit("My title", "My unit", null, "My text");
        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => mine.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));

        refused.Code.ShouldBe(ConflictException.Concurrent);
        Position now = await bed.ReadAsync(c => c.Positions.AsNoTracking().SingleAsync(p => p.Id == stored.Id, Ct));
        now.Title.ShouldBe("Their title"); // the other change stays
    }

    [Fact]
    public async Task AC8_another_organizations_position_is_neither_found_nor_listed()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        Position mine = NewPosition(bed, 1);
        Position theirs = NewPosition(bed, 1, tenantId: globex.Id);
        await bed.StoreAsync(mine, theirs);

        using IServiceScope scope = bed.Services.CreateScope();
        IPositionRepository positions = scope.ServiceProvider.GetRequiredService<IPositionRepository>();
        (await positions.FindAsync(theirs.Id, PositionScope.All, Ct)).ShouldBeNull();
        (await positions.ListAsync(PositionScope.All, Ct)).Select(p => p.Id).ShouldBe([mine.Id]);
    }

    [Fact]
    public async Task AC4_and_AC7_the_list_is_newest_first_and_the_row_rule_applies_in_the_query()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User hilal = bed.NewUser("hilal@acme.test", Role.HiringManager);
        User oya = bed.NewUser("oya@acme.test", Role.HiringManager);
        Position first = NewPosition(bed, 1, hiringManager: hilal.Id);
        Position second = NewPosition(bed, 2, hiringManager: oya.Id);
        Position third = NewPosition(bed, 3, hiringManager: hilal.Id);
        await bed.StoreAsync(hilal, oya, first, second, third);

        using IServiceScope scope = bed.Services.CreateScope();
        IPositionRepository positions = scope.ServiceProvider.GetRequiredService<IPositionRepository>();
        (await positions.ListAsync(PositionScope.All, Ct)).Select(p => p.Id).ShouldBe([third.Id, second.Id, first.Id]);
        (await positions.ListAsync(PositionScope.NamingHiringManager(hilal.Id), Ct)).Select(p => p.Id).ShouldBe([third.Id, first.Id]);
        (await positions.FindAsync(second.Id, PositionScope.NamingHiringManager(hilal.Id), Ct)).ShouldBeNull();
        (await positions.FindAsync(first.Id, PositionScope.NamingHiringManager(hilal.Id), Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task The_staff_directory_knows_the_organizations_active_hiring_managers_and_every_name()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        User active = bed.NewUser("hilal@acme.test", Role.HiringManager);
        User employee = bed.NewUser("emre@acme.test", Role.Employee);
        User former = bed.NewUser("deniz@acme.test", Role.HiringManager, UserStatus.Deactivated);
        User invited = bed.NewUser("ilker@acme.test", Role.HiringManager, UserStatus.Invited);
        var elsewhere = new User(Guid.CreateVersion7(), globex.Id, "Gizem", "gizem@globex.test", "hash", Role.HiringManager, Now);
        await bed.StoreAsync(active, employee, former, invited, elsewhere);

        using IServiceScope scope = bed.Services.CreateScope();
        IStaffDirectory staff = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        (await staff.IsActiveHiringManagerAsync(active.Id, Ct)).ShouldBeTrue();
        foreach (User ineligible in new[] { employee, former, invited, elsewhere })
        {
            (await staff.IsActiveHiringManagerAsync(ineligible.Id, Ct)).ShouldBeFalse(ineligible.Email);
        }

        (await staff.ListActiveHiringManagersAsync(Ct)).ShouldBe([new StaffMember(active.Id, active.FullName)]);
        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync([active.Id, former.Id, elsewhere.Id], Ct);
        names.Keys.ShouldBe([active.Id, former.Id], ignoreOrder: true);
    }

    [Theory]
    [InlineData("UPDATE position_change_records SET kind = 'Closed'")]
    [InlineData("DELETE FROM position_change_records")]
    [InlineData("TRUNCATE position_change_records")]
    public async Task AC9_the_database_refuses_to_change_or_remove_a_record(string statement)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = NewPosition(bed, 1);
        var record = new PositionChangeRecord(Guid.CreateVersion7(), position.TenantId, bed.Administrator.Id, position.Id, PositionChangeKind.Created, Now, null, PositionStatus.Draft);
        await bed.StoreAsync(position, record);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() =>
            bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync(statement, Ct)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        (await bed.ReadAsync(c => c.PositionChangeRecords.CountAsync(Ct))).ShouldBe(1);
    }

}
