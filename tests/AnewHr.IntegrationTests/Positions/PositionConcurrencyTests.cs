using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Positions;

/// <summary>
/// Spec 0008, AC-2, AC-5 and AC-6 under concurrency on PostgreSQL. Each race holds the row the parallel
/// requests contend for in a test transaction, asserts they were seen waiting for it (the race was hit),
/// and sits next to a deterministic test of the same rule (Known traps, spec 0004 L-a/F-1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PositionConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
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
    public async Task AC5_an_edit_from_an_outdated_view_is_refused_as_changed_meanwhile_and_the_other_change_stays()
    {
        // Deterministic: Sena loads the draft, Mert edits it, then Sena saves what she loaded.
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint senasView = await install.Positions.VersionAsync(sena, id);

        (await install.Positions.EditAsync(mert, id, senasView, title: "Mert's title")).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await install.Positions.EditAsync(sena, id, senasView, title: "Sena's title");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.StoredAsync(id)).Title.ShouldBe("Mert's title");
        (await install.RecordsAsync(id)).ShouldBe(2); // created, Mert's edit
    }

    [Theory]
    [InlineData("open")]
    [InlineData("close")]
    public async Task AC5_an_edit_based_on_a_view_from_before_a_status_change_is_refused_as_changed_meanwhile(string change)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint senasView = await install.Positions.VersionAsync(sena, id);

        (await install.Positions.ChangeStatusAsync(mert, id, change, senasView)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await install.Positions.EditAsync(sena, id, senasView);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.StoredAsync(id)).Title.ShouldBe("Backend Developer");
    }

    [Fact]
    public async Task AC6_a_status_change_from_an_outdated_view_is_refused_as_changed_meanwhile()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint loaded = await install.Positions.VersionAsync(sena, id);

        (await install.Positions.ChangeStatusAsync(mert, id, "open", loaded)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await install.Positions.ChangeStatusAsync(sena, id, "close", loaded);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.StoredAsync(id)).Status.ShouldBe(PositionStatus.Open);
    }

    [Fact]
    public async Task AC6_two_status_changes_at_the_same_moment_exactly_one_succeeds_the_other_is_changed_meanwhile()
    {
        // Both requests loaded the same version; the test holds the position's row, so both reach their UPDATE
        // and wait on it together. Released, one updates; the other's row-version check then finds a new version.
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint loaded = await install.Positions.VersionAsync(sena, id);
        Task<ApiResult> opening, closing;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM positions WHERE id = {id} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            opening = install.Positions.ChangeStatusAsync(sena, id, "open", loaded);
            closing = install.Positions.ChangeStatusAsync(mert, id, "close", loaded);
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (opening.IsCompleted || closing.IsCompleted).ShouldBeFalse("both changes wait for the held position row");

            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both changes were seen waiting on the row");
        ApiResult[] answers = await Task.WhenAll(opening, closing).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("positions.changed");
        Position stored = await install.StoredAsync(id);
        stored.Status.ShouldBe(answers[0].Status == HttpStatusCode.OK ? PositionStatus.Open : PositionStatus.Closed);
        (await install.RecordsAsync(id)).ShouldBe(2); // created, and the one change that happened
    }

    [Fact]
    public async Task AC2_positions_created_at_the_same_moment_get_distinct_consecutive_numbers()
    {
        // The test takes the organization's counter row for the year (as a creation in flight does) and rolls
        // back: the 20 parallel creations queue on it, are seen waiting, then number 1..20 among themselves.
        const int Creations = 20;
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        int year = DateTimeOffset.UtcNow.Year;
        Task<ApiResult>[] creations;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO position_number_counters (tenant_id, year, last_number) VALUES ({install.AcmeId}, {year}, 1) ON CONFLICT (tenant_id, year) DO UPDATE SET last_number = position_number_counters.last_number + 1",
                Ct);

            creations = [.. Enumerable.Range(0, Creations).Select(i => install.Positions.CreateAsync(i % 2 == 0 ? sena : mert, title: $"Position {i}"))];
            waiters = await AwaitWaitersAsync(connectionString, 2);
            creations.ShouldAllBe(c => !c.IsCompleted, "every creation waits for the held counter");

            await held.RollbackAsync(Ct); // a creation that fails gives its number back
        }

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: creations were seen waiting on the counter");
        ApiResult[] created = await Task.WhenAll(creations).WaitAsync(TimeSpan.FromSeconds(60), Ct);
        created.ShouldAllBe(c => c.Status == HttpStatusCode.Created);
        string[] ids = [.. created.Select(c => c.Json.GetProperty("businessId").GetString()!)];
        ids.ShouldAllBe(businessId => businessId.StartsWith($"POZ-{year}-", StringComparison.Ordinal));
        ids.Select(businessId => int.Parse(businessId.Split('-')[2], System.Globalization.CultureInfo.InvariantCulture)).Order()
            .ShouldBe(Enumerable.Range(1, Creations));
        (await install.RecordsAsync()).ShouldBe(Creations);
    }
}
