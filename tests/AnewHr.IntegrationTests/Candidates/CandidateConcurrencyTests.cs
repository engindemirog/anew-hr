using System.Globalization;
using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0010, AC-2, AC-5 and AC-6 under concurrency on PostgreSQL. Each race holds the row the parallel
/// requests contend for in a test transaction, asserts they were seen waiting for it (the race was hit), and
/// sits next to a deterministic test of the same rule (CandidatePersistenceTests, ApplicationPersistenceTests;
/// Known traps, spec 0004 L-a/F-1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidateConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Waits until at least <paramref name="expected"/> sessions wait for a lock: the race is on.</summary>
    private static async Task<int> AwaitWaitersAsync(string connectionString, int expected)
    {
        int seen = 0;
        for (int attempt = 0; attempt < 150 && seen < expected; attempt++)
        {
            seen = await PositionPersistenceTests.LockWaitersAsync(connectionString);
            if (seen < expected)
            {
                await Task.Delay(100, Ct);
            }
        }

        return seen;
    }

    [Fact]
    public async Task AC2_candidates_recorded_at_the_same_moment_get_distinct_consecutive_numbers_with_no_gap()
    {
        // The test takes the organization's counter row (as a recording in flight does) and rolls back: the 20
        // parallel recordings queue on it, are seen waiting, then number 1..20 among themselves.
        const int Recordings = 20;
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Task<ApiResult>[] recordings;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO candidate_number_counters (tenant_id, last_number) VALUES ({install.AcmeId}, 1) ON CONFLICT (tenant_id) DO UPDATE SET last_number = candidate_number_counters.last_number + 1",
                Ct);

            recordings = [.. Enumerable.Range(0, Recordings).Select(i => candidates.RecordAsync(i % 2 == 0 ? sena : mert, fullName: $"Candidate {i}"))];
            waiters = await AwaitWaitersAsync(connectionString, 2);
            recordings.ShouldAllBe(c => !c.IsCompleted, "every recording waits for the held counter");

            await held.RollbackAsync(Ct); // a recording that fails gives its number back
        }

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: recordings were seen waiting on the counter");
        ApiResult[] recorded = await Task.WhenAll(recordings).WaitAsync(TimeSpan.FromSeconds(60), Ct);
        recorded.ShouldAllBe(c => c.Status == HttpStatusCode.Created);
        recorded.Select(c => int.Parse(c.Json.GetProperty("businessId").GetString()!.Split('-')[1], CultureInfo.InvariantCulture)).Order()
            .ShouldBe(Enumerable.Range(1, Recordings));
        (await candidates.CandidateRecordsAsync()).Count.ShouldBe(Recordings);
    }

    [Fact]
    public async Task AC2_two_organizations_each_start_at_A_0001()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var candidates = new CandidateApi(install.Auth, install);

        (await candidates.RecordAsync(await install.TokenAsync("sena@acme.test"))).Json.GetProperty("businessId").GetString().ShouldBe("A-0001");
        (await candidates.RecordAsync(await install.TokenAsync("gizem@globex.test"))).Json.GetProperty("businessId").GetString().ShouldBe("A-0001");
    }

    [Fact]
    public async Task AC5_a_consent_change_from_an_outdated_view_is_refused_as_changed_meanwhile_and_the_other_change_stays()
    {
        // Deterministic: Sena and Mert load the record; Mert records the withdrawal, then Sena saves what she loaded.
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await candidates.RecordedAsync(sena);
        uint loaded = await candidates.VersionAsync(sena, id);
        string today = CandidateApi.Iso(candidates.Today);

        (await candidates.ConsentAsync(mert, id, "Withdrawn", today, loaded)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await candidates.ConsentAsync(sena, id, "Withdrawn", today, loaded);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "candidates.changed"));
        (await candidates.StoredAsync(id)).ConsentStatus.ShouldBe(ConsentStatus.Withdrawn);
        (await candidates.CandidateRecordsAsync()).Count.ShouldBe(2); // created, Mert's change
    }

    [Fact]
    public async Task AC5_two_consent_changes_at_the_same_moment_exactly_one_succeeds_the_other_is_changed_meanwhile()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await candidates.RecordedAsync(sena);
        uint loaded = await candidates.VersionAsync(sena, id);
        string today = CandidateApi.Iso(candidates.Today);
        Task<ApiResult> first, second;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM candidates WHERE id = {id} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            first = candidates.ConsentAsync(sena, id, "Withdrawn", today, loaded);
            second = candidates.ConsentAsync(mert, id, "Withdrawn", today, loaded);
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (first.IsCompleted || second.IsCompleted).ShouldBeFalse("both changes wait for the held candidate row");

            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both changes were seen waiting on the row");
        ApiResult[] answers = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("candidates.changed");
        (await candidates.CandidateRecordsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC6_an_add_racing_a_close_lands_while_the_position_was_open_or_is_refused_as_not_open()
    {
        // The test holds the position's row; the add (FOR SHARE) and the close (UPDATE) both wait on it. Released,
        // either the add takes its share lock first (the close then waits for it and the application stays on a
        // position that was open when it landed), or the close commits first and the add reads Closed.
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid candidate = await candidates.RecordedAsync(sena);
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        uint version = await install.Positions.VersionAsync(sena, position);
        Task<ApiResult> adding, closing;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM positions WHERE id = {position} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            adding = candidates.AddApplicationAsync(sena, candidate, position);
            closing = install.Positions.ChangeStatusAsync(mert, position, "close", version);
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (adding.IsCompleted || closing.IsCompleted).ShouldBeFalse("the add and the close wait for the held position row");

            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: the add and the close were seen waiting on the row");
        ApiResult[] answers = await Task.WhenAll(adding, closing).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        ApiResult added = answers[0];
        answers[1].Status.ShouldBe(HttpStatusCode.OK, "a share lock never changes the position's version, so the close succeeds");
        (await install.StoredAsync(position)).Status.ShouldBe(PositionStatus.Closed);
        if (added.Status == HttpStatusCode.OK)
        {
            (await candidates.ApplicationsAsync()).ShouldHaveSingleItem().PositionId.ShouldBe(position);
        }
        else
        {
            (added.Status, added.Code).ShouldBe((HttpStatusCode.Conflict, "applications.position-not-open"));
            (await candidates.ApplicationsAsync()).ShouldBeEmpty();
            (await candidates.ApplicationRecordsAsync()).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task AC6_a_close_waiting_for_an_adds_share_lock_takes_its_time_after_the_wait_never_before_the_application()
    {
        // Deterministic (VERIFY round 1, L-1): an add in flight holds the position's row FOR SHARE; the close is seen
        // waiting; the clock moves on and the add lands. The close's time is read once it holds the row, so the
        // position never reads as closed before an application it accepted.
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid candidate = await candidates.RecordedAsync(sena);
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        uint version = await install.Positions.VersionAsync(sena, position);
        Task<ApiResult> closing;
        DateTimeOffset appliedAt;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction adding = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM positions WHERE id = {position} AND tenant_id = {install.AcmeId} FOR SHARE", Ct);

            closing = install.Positions.ChangeStatusAsync(mert, position, "close", version);
            (await AwaitWaitersAsync(connectionString, 1)).ShouldBe(1, "the close waits for the add's share lock");
            closing.IsCompleted.ShouldBeFalse();

            install.Clock.Advance(TimeSpan.FromMinutes(1)); // time passes while the close waits
            appliedAt = install.Clock.GetUtcNow();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO applications (id, tenant_id, candidate_id, position_id, stage, masked, applied_at, created_by_user_id) VALUES ({Guid.CreateVersion7()}, {install.AcmeId}, {candidate}, {position}, 'Screening', true, {appliedAt}, {install.Specialist.Id})",
                Ct);
            await adding.CommitAsync(Ct);
        }

        (await closing.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.OK);
        Position closed = await install.StoredAsync(position);
        closed.Status.ShouldBe(PositionStatus.Closed);
        closed.ClosedAt.ShouldNotBeNull().ShouldBeGreaterThanOrEqualTo(appliedAt, "closed_at is never earlier than an application it accepted");
        (await candidates.ApplicationsAsync()).ShouldHaveSingleItem().AppliedAt.ShouldBe(appliedAt);
    }

    [Fact]
    public async Task AC6_two_identical_adds_at_the_same_moment_exactly_one_succeeds_the_other_is_already_applied()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid candidate = await candidates.RecordedAsync(sena);
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        Task<ApiResult> first, second;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM positions WHERE id = {position} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            first = candidates.AddApplicationAsync(sena, candidate, position);
            second = candidates.AddApplicationAsync(mert, candidate, position);
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (first.IsCompleted || second.IsCompleted).ShouldBeFalse("both adds wait for the held position row");

            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both adds were seen waiting on the row");
        ApiResult[] answers = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("applications.already-applied");
        (await candidates.ApplicationsAsync()).Count.ShouldBe(1);
        (await candidates.ApplicationRecordsAsync()).Count.ShouldBe(1);
    }
}
