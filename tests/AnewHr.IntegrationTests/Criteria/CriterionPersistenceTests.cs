using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Criteria;

/// <summary>
/// Spec 0009, AC-3, AC-5, AC-7 and AC-8 at the repository level on PostgreSQL: criteria load with their
/// position in order and without removed ones, a criteria change moves the position's version, the
/// position's row lock queues changes, the tenant filter, and the append-only record.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CriterionPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static Position NewPosition(PersistenceBed bed, int number = 1, Guid? tenantId = null) =>
        Position.Create(Guid.CreateVersion7(), tenantId ?? bed.Administrator.TenantId, 2026, number, $"Position {number}", "Engineering", null, "We are hiring.", bed.Administrator.Id, Now);

    private static Position WithCriteria(Position position, params string[] texts)
    {
        foreach (string text in texts)
        {
            position.AddCriterion(Guid.CreateVersion7(), text, CriterionType.Required, "CV", Now);
        }

        return position;
    }

    [Fact]
    public async Task The_model_has_no_change_without_a_migration()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());

        (await bed.ReadAsync(c => Task.FromResult(c.Database.HasPendingModelChanges()))).ShouldBeFalse();
    }

    [Fact]
    public async Task AC3_a_position_loads_with_its_criteria_in_order_and_without_removed_ones_which_stay_stored()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = WithCriteria(NewPosition(bed), "A", "B", "C");
        position.MoveCriterion(position.Criteria[2].Id, MoveDirection.Up);
        Guid removed = position.Criteria[0].Id;
        position.RemoveCriterion(removed, Now);
        await bed.StoreAsync(position);

        using IServiceScope scope = bed.Services.CreateScope();
        Position loaded = (await scope.ServiceProvider.GetRequiredService<IPositionRepository>().FindAsync(position.Id, PositionScope.All, Ct))!;

        loaded.Criteria.Select(c => (c.Text, c.SortOrder)).ShouldBe([("C", 1), ("B", 2)]);
        loaded.CriteriaRevision.ShouldBe(5);
        Criterion kept = await bed.ReadAsync(c => c.Criteria.AsNoTracking().SingleAsync(x => x.Id == removed, Ct));
        (kept.Text, kept.RemovedAt).ShouldBe(("A", (DateTimeOffset?)Now));
    }

    [Fact]
    public async Task AC5_a_criteria_change_moves_the_positions_version_and_one_from_an_older_version_changes_nothing()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position stored = WithCriteria(NewPosition(bed), "A");
        await bed.StoreAsync(stored);

        using IServiceScope mine = bed.Services.CreateScope();
        IPositionRepository myPositions = mine.ServiceProvider.GetRequiredService<IPositionRepository>();
        Position loaded = (await myPositions.FindAsync(stored.Id, PositionScope.All, Ct))!;
        uint version = myPositions.VersionOf(loaded);

        using (IServiceScope theirs = bed.Services.CreateScope())
        {
            IPositionRepository theirPositions = theirs.ServiceProvider.GetRequiredService<IPositionRepository>();
            Position their = (await theirPositions.FindAsync(stored.Id, PositionScope.All, Ct))!;
            their.AddCriterion(Guid.CreateVersion7(), "Theirs", CriterionType.Preferred, "Interview", Now);
            await theirs.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            theirPositions.VersionOf(their).ShouldNotBe(version, "a criteria change is a change of the position");
        }

        loaded.AddCriterion(Guid.CreateVersion7(), "Mine", CriterionType.Required, "CV", Now);
        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => mine.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));

        refused.Code.ShouldBe(ConflictException.Concurrent);
        List<string> texts = await bed.ReadAsync(c => c.Criteria.AsNoTracking().Where(x => x.PositionId == stored.Id).OrderBy(x => x.SortOrder).Select(x => x.Text).ToListAsync(Ct));
        texts.ShouldBe(["A", "Theirs"]); // the other change stays, mine left nothing behind
    }

    [Fact]
    public async Task AC5_the_position_lock_makes_a_second_change_wait_until_the_first_ends()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Position position = NewPosition(bed);
        await bed.StoreAsync(position);

        using IServiceScope first = bed.Services.CreateScope();
        await using IDbContextTransaction held = await first.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        await first.ServiceProvider.GetRequiredService<IPositionRepository>().LockAsync(position.Id, Ct);

        using IServiceScope second = bed.Services.CreateScope();
        await using IDbContextTransaction waiting = await second.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        Task locking = second.ServiceProvider.GetRequiredService<IPositionRepository>().LockAsync(position.Id, Ct);

        int waiters = 0;
        for (int attempt = 0; attempt < 50 && waiters == 0; attempt++)
        {
            waiters = await PositionPersistenceTests.LockWaitersAsync(connectionString);
            if (waiters == 0)
            {
                await Task.Delay(100, Ct);
            }
        }

        waiters.ShouldBe(1, "the second change waits for the position's row");
        locking.IsCompleted.ShouldBeFalse();
        await held.CommitAsync(Ct);
        await locking.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    [Fact]
    public async Task AC7_the_lock_names_the_tenant_so_another_organizations_position_is_never_held()
    {
        // Raw SQL skips the tenant filter (Known traps): the statement writes the tenant itself.
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        Position theirs = NewPosition(bed, tenantId: globex.Id);
        await bed.StoreAsync(theirs);

        using IServiceScope scope = bed.Services.CreateScope();
        await using IDbContextTransaction transaction = await scope.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        await scope.ServiceProvider.GetRequiredService<IPositionRepository>().LockAsync(theirs.Id, Ct);

        // Had the lock taken Globex's row, this update would wait for it.
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var update = new NpgsqlCommand("SET lock_timeout = '2s'; UPDATE positions SET title = 'Still free' WHERE id = @id", connection);
        update.Parameters.AddWithValue("id", theirs.Id);
        (await update.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task AC7_another_organizations_criteria_are_not_seen()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        Position mine = WithCriteria(NewPosition(bed), "Mine");
        Position theirs = WithCriteria(NewPosition(bed, tenantId: globex.Id), "Theirs");
        await bed.StoreAsync(mine, theirs);

        (await bed.ReadAsync(c => c.Criteria.Select(x => x.Text).ToListAsync(Ct))).ShouldBe(["Mine"]);
    }

    [Fact]
    public async Task AC8_a_record_keeps_kind_types_and_places_and_holds_no_text()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = WithCriteria(NewPosition(bed), "A", "B");
        CriterionChange moved = position.MoveCriterion(position.Criteria[1].Id, MoveDirection.Up);
        var record = new CriterionChangeRecord(Guid.CreateVersion7(), position.TenantId, bed.Administrator.Id, position.Id, moved, Now);
        await bed.StoreAsync(position, record);

        CriterionChangeRecord stored = await bed.ReadAsync(c => c.CriterionChangeRecords.AsNoTracking().SingleAsync(Ct));

        (stored.ActorUserId, stored.PositionId, stored.CriterionId, stored.Kind, stored.At).ShouldBe((bed.Administrator.Id, position.Id, moved.CriterionId, CriterionChangeKind.Moved, Now));
        (stored.TypeBefore, stored.TypeAfter, stored.PlaceBefore, stored.PlaceAfter).ShouldBe(((CriterionType?)CriterionType.Required, (CriterionType?)CriterionType.Required, (int?)2, (int?)1));
        List<string> columns = await bed.ReadAsync(c => c.Database.SqlQuery<string>(
            $"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = 'criterion_change_records' AND data_type IN ('text', 'character varying') ORDER BY column_name").ToListAsync(Ct));
        columns.ShouldBe(["kind", "type_after", "type_before"], "no free text: only the kind and the type names");
    }

    [Theory]
    [InlineData("UPDATE criterion_change_records SET kind = 'Removed'")]
    [InlineData("DELETE FROM criterion_change_records")]
    [InlineData("TRUNCATE criterion_change_records")]
    public async Task AC8_the_database_refuses_to_change_or_remove_a_record(string statement)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = NewPosition(bed);
        CriterionChange added = position.AddCriterion(Guid.CreateVersion7(), "A", CriterionType.Required, "CV", Now);
        var record = new CriterionChangeRecord(Guid.CreateVersion7(), position.TenantId, bed.Administrator.Id, position.Id, added, Now);
        await bed.StoreAsync(position, record);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() =>
            bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync(statement, Ct)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        (await bed.ReadAsync(c => c.CriterionChangeRecords.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task AC1_the_database_refuses_a_type_other_than_Required_or_Preferred()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = WithCriteria(NewPosition(bed), "A");
        await bed.StoreAsync(position);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() =>
            bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync("UPDATE criteria SET type = 'Mandatory'", Ct)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }
}
