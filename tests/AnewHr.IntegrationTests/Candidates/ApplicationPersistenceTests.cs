using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Applications;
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

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0010, AC-6, AC-7, AC-9 at the repository level on PostgreSQL, each by itself: the unique index between
/// two identical adds, the position's share lock against a close, the masked projection and the append-only record.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ApplicationPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeSpan Waits = TimeSpan.FromMilliseconds(750);

    private static Position OpenPosition(PersistenceBed bed, int number, Guid? tenantId = null)
    {
        Position position = Position.Create(Guid.CreateVersion7(), tenantId ?? bed.Administrator.TenantId, 2026, number, $"Position {number}", "Engineering", null, "We are hiring.", bed.Administrator.Id, CandidatePersistenceTests.Now);
        position.Open(CandidatePersistenceTests.Now);
        return position;
    }

    private static JobApplication NewApplication(PersistenceBed bed, Candidate candidate, Position position, int minutes = 0) =>
        JobApplication.Create(Guid.CreateVersion7(), bed.Administrator.TenantId, candidate.Id, position.Id, bed.Administrator.Id, CandidatePersistenceTests.Now.AddMinutes(minutes));

    /// <summary>Runs <paramref name="work"/> with the application ports inside one transaction of its own scope, committing at the end.</summary>
    private static async Task<T> InTransactionAsync<T>(PersistenceBed bed, Func<IApplicationRepository, Task<T>> work)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(Ct);
        T result = await work(scope.ServiceProvider.GetRequiredService<IApplicationRepository>());
        await transaction.CommitAsync(Ct);
        return result;
    }

    [Fact]
    public async Task AC6_an_application_is_inserted_once_per_candidate_and_position_the_second_identical_add_inserts_nothing()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position first = OpenPosition(bed, 1);
        Position second = OpenPosition(bed, 2);
        await bed.StoreAsync(candidate, first, second);

        (await InTransactionAsync(bed, a => a.AddIfAbsentAsync(NewApplication(bed, candidate, first), Ct))).ShouldBeTrue();
        (await InTransactionAsync(bed, a => a.AddIfAbsentAsync(NewApplication(bed, candidate, first), Ct))).ShouldBeFalse();
        (await InTransactionAsync(bed, a => a.AddIfAbsentAsync(NewApplication(bed, candidate, second), Ct))).ShouldBeTrue();

        List<JobApplication> stored = await bed.ReadAsync(c => c.Applications.AsNoTracking().ToListAsync(Ct));
        stored.Count.ShouldBe(2);
        stored.ShouldAllBe(a => a.Stage == ApplicationStage.Screening && a.Masked && a.TenantId == bed.Administrator.TenantId);
    }

    [Fact]
    public async Task AC6_a_second_identical_add_waits_for_the_first_and_then_inserts_nothing()
    {
        // Deterministic: the first transaction inserted and holds the index entry; the second waits on it, then finds it.
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position position = OpenPosition(bed, 1);
        await bed.StoreAsync(candidate, position);
        using IServiceScope first = bed.Services.CreateScope();
        AnewHrDbContext firstContext = first.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction firstTransaction = await firstContext.Database.BeginTransactionAsync(Ct);
        (await first.ServiceProvider.GetRequiredService<IApplicationRepository>().AddIfAbsentAsync(NewApplication(bed, candidate, position), Ct)).ShouldBeTrue();

        Task<bool> second = InTransactionAsync(bed, a => a.AddIfAbsentAsync(NewApplication(bed, candidate, position), Ct));
        await Task.WhenAny(second, Task.Delay(Waits, Ct));
        second.IsCompleted.ShouldBeFalse("the second add waits for the first one's index entry");
        (await PositionPersistenceTests.LockWaitersAsync(connectionString)).ShouldBe(1);

        await firstTransaction.CommitAsync(Ct);
        (await second.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBeFalse();
        (await bed.ReadAsync(c => c.Applications.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task AC6_the_share_lock_waits_for_a_close_in_flight_and_then_reads_closed()
    {
        // Deterministic: a close holds the position's row (its UPDATE); the add's FOR SHARE waits and, once the
        // close commits, sees Closed — never an application on a closed position.
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Position position = OpenPosition(bed, 1);
        await bed.StoreAsync(position);
        using IServiceScope closer = bed.Services.CreateScope();
        AnewHrDbContext closing = closer.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction closeTransaction = await closing.Database.BeginTransactionAsync(Ct);
        Position loaded = await closing.Positions.SingleAsync(p => p.Id == position.Id, Ct);
        loaded.Close(CandidatePersistenceTests.Now);
        await closing.SaveChangesAsync(Ct);

        Task<PositionStatus?> status = InTransactionAsync(bed, a => a.ShareLockPositionAsync(position.Id, Ct));
        await Task.WhenAny(status, Task.Delay(Waits, Ct));
        status.IsCompleted.ShouldBeFalse("the share lock waits for the close in flight");
        (await PositionPersistenceTests.LockWaitersAsync(connectionString)).ShouldBe(1);

        await closeTransaction.CommitAsync(Ct);
        (await status.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBe(PositionStatus.Closed);
    }

    [Fact]
    public async Task AC6_a_close_waits_for_the_share_lock_and_the_share_lock_leaves_the_positions_version()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Position position = OpenPosition(bed, 1);
        await bed.StoreAsync(position);
        uint versionBefore = await bed.ReadAsync(async c => c.Entry(await c.Positions.SingleAsync(p => p.Id == position.Id, Ct)).Property<uint>("Version").CurrentValue);
        using IServiceScope adder = bed.Services.CreateScope();
        AnewHrDbContext adding = adder.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction addTransaction = await adding.Database.BeginTransactionAsync(Ct);
        (await adder.ServiceProvider.GetRequiredService<IApplicationRepository>().ShareLockPositionAsync(position.Id, Ct)).ShouldBe(PositionStatus.Open);
        uint versionWhileShared = await bed.ReadAsync(async c => c.Entry(await c.Positions.SingleAsync(p => p.Id == position.Id, Ct)).Property<uint>("Version").CurrentValue);

        Task close = bed.ReadAsync(async c =>
        {
            Position p = await c.Positions.SingleAsync(x => x.Id == position.Id, Ct);
            p.Close(CandidatePersistenceTests.Now);
            return await c.SaveChangesAsync(Ct);
        });
        await Task.WhenAny(close, Task.Delay(Waits, Ct));
        close.IsCompleted.ShouldBeFalse("the close waits for the add's share lock");
        (await PositionPersistenceTests.LockWaitersAsync(connectionString)).ShouldBe(1);

        await addTransaction.CommitAsync(Ct);
        await close.WaitAsync(TimeSpan.FromSeconds(15), Ct); // the version the close loaded still holds: FOR SHARE left xmin alone
        versionWhileShared.ShouldBe(versionBefore);
    }

    [Fact]
    public async Task AC8_another_organizations_position_is_not_share_locked_and_the_projections_stay_in_the_organization()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        Position theirs = OpenPosition(bed, 1, tenantId: globex.Id);
        await bed.StoreAsync(theirs);

        (await InTransactionAsync(bed, a => a.ShareLockPositionAsync(theirs.Id, Ct))).ShouldBeNull();
        (await InTransactionAsync(bed, a => a.ListMaskedForPositionAsync(theirs.Id, Ct))).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC7_the_masked_projection_reads_only_the_business_id_newest_first()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Candidate first = CandidatePersistenceTests.NewCandidate(bed, 1);
        Candidate second = CandidatePersistenceTests.NewCandidate(bed, 2);
        Position position = OpenPosition(bed, 1);
        await bed.StoreAsync(first, second, position, NewApplication(bed, first, position, minutes: 1), NewApplication(bed, second, position, minutes: 2));

        IReadOnlyList<MaskedApplicationView> views = await InTransactionAsync(bed, a => a.ListMaskedForPositionAsync(position.Id, Ct));
        IReadOnlyList<CandidateApplication> ofFirst = await InTransactionAsync(bed, a => a.ListForCandidateAsync(first.Id, Ct));

        views.Select(v => v.CandidateBusinessId).ShouldBe(["A-0002", "A-0001"]);
        views.ShouldAllBe(v => v.Masked && v.Stage == ApplicationStage.Screening);
        ofFirst.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            a => a.PositionBusinessId.ShouldBe("POZ-2026-001"),
            a => a.PositionTitle.ShouldBe("Position 1"),
            a => a.AppliedAt.ShouldBe(CandidatePersistenceTests.Now.AddMinutes(1)));
    }

    [Theory]
    [InlineData("UPDATE application_change_records SET new_stage = 'Interview'")]
    [InlineData("DELETE FROM application_change_records")]
    [InlineData("TRUNCATE application_change_records")]
    public async Task AC9_the_database_refuses_to_change_or_remove_an_application_record(string statement)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position position = OpenPosition(bed, 1);
        JobApplication application = NewApplication(bed, candidate, position);
        var record = new ApplicationChangeRecord(Guid.CreateVersion7(), bed.Administrator.TenantId, bed.Administrator.Id, application.Id, candidate.Id, position.Id, ApplicationChangeKind.Created, CandidatePersistenceTests.Now, ApplicationStage.Screening);
        await bed.StoreAsync(candidate, position, application, record);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync(statement, Ct)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        (await bed.ReadAsync(c => c.ApplicationChangeRecords.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task AC6_an_application_stage_outside_the_four_is_refused_by_the_database()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position position = OpenPosition(bed, 1);
        await bed.StoreAsync(candidate, position, NewApplication(bed, candidate, position));

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync("UPDATE applications SET stage = 'Archived'", Ct)));

        refused.ConstraintName.ShouldBe("ck_applications_stage");
    }
}
