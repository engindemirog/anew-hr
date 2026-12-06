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
/// Spec 0022, AC-6 under concurrency on PostgreSQL: each race holds the row the parallel requests contend for in a test
/// transaction and asserts they were seen waiting (the race was hit; Known traps, spec 0004). Two imports, and an import
/// and a hand recording, take distinct consecutive numbers; two imports of the same person create one; an import racing
/// a close lands while the position was open or is refused whole.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidateImportConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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

    /// <summary>Runs <paramref name="start"/> while the test holds the organization's candidate number counter, then rolls back.</summary>
    private static async Task<(T[] Answers, int Waiters)> WhileCounterHeldAsync<T>(PositionInstall install, string connectionString, int expected, Func<Task<T>[]> start)
    {
        Task<T>[] running;
        int waiters;
        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO candidate_number_counters (tenant_id, last_number) VALUES ({install.AcmeId}, 1) ON CONFLICT (tenant_id) DO UPDATE SET last_number = candidate_number_counters.last_number + 1",
                Ct);
            running = start();
            waiters = await AwaitWaitersAsync(connectionString, expected);
            running.ShouldAllBe(t => !t.IsCompleted, "every request waits for the held counter");
            await held.RollbackAsync(Ct);
        }

        return (await Task.WhenAll(running).WaitAsync(TimeSpan.FromSeconds(60), Ct), waiters);
    }

    private static int Number(Candidate candidate) => int.Parse(candidate.BusinessId.Split('-')[1], CultureInfo.InvariantCulture);

    [Fact]
    public async Task AC6_two_imports_and_a_hand_recording_at_the_same_moment_take_distinct_consecutive_numbers()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        (ApiResult[] answers, int waiters) = await WhileCounterHeldAsync<ApiResult>(install, connectionString, 3, () =>
        [
            import.ImportAsync(sena, position, import.File(20, "first")),
            import.ImportAsync(mert, position, import.File(30, "second")),
            import.Candidates.RecordAsync(sena, fullName: "By Hand", email: "byhand@example.test"),
        ]);

        waiters.ShouldBeGreaterThanOrEqualTo(3, "the race was hit: all three were seen waiting on the counter");
        answers.ShouldAllBe(a => a.Status == HttpStatusCode.Created);
        List<Candidate> all = [.. await Task.WhenAll(
            Enumerable.Range(1, 20).Select(i => $"first {i}").Concat(Enumerable.Range(1, 30).Select(i => $"second {i}")).Append("By Hand").Select(import.Candidates.StoredByNameAsync))];
        all.Select(Number).Order().ShouldBe(Enumerable.Range(1, 51));
        foreach (string prefix in new[] { "first", "second" })
        {
            int[] numbers = [.. all.Where(c => c.FullName.StartsWith(prefix + " ", StringComparison.Ordinal)).OrderBy(c => int.Parse(c.FullName.Split(' ')[1], CultureInfo.InvariantCulture)).Select(Number)];
            numbers.ShouldBe(Enumerable.Range(numbers[0], numbers.Length), $"one import's numbers are consecutive in row order ({prefix})");
        }

        (await import.EntriesAsync()).Select(e => (int)e.Detail.CandidatesCreated).Order().ShouldBe([20, 30]);
    }

    /// <summary>Review round 1, M-2: the position's capacity is counted after the counter is taken, so the second import sees the first's rows.</summary>
    [Fact]
    public async Task AC4_AC6_two_300_row_imports_into_an_empty_position_at_the_same_moment_never_exceed_500()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        (ApiResult[] answers, int waiters) = await WhileCounterHeldAsync<ApiResult>(install, connectionString, 2, () =>
            [import.ImportAsync(sena, position, import.File(300, "first")), import.ImportAsync(mert, position, import.File(300, "second"))]);

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: both imports were seen waiting on the counter");
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
        ApiResult refused = answers.Single(a => a.Status == HttpStatusCode.Conflict);
        (refused.Code, refused.Json.GetProperty("placesLeft").GetInt32()).ShouldBe(("import.too-many-applications", 200), refused.Body);
        (await import.Candidates.ApplicationsAsync()).Count(a => a.PositionId == position).ShouldBe(300);
        (await import.EntriesAsync()).ShouldHaveSingleItem().Detail.CandidatesCreated.ShouldBe((short)300);
    }

    [Fact]
    public async Task AC6_two_imports_of_the_same_person_at_the_same_moment_create_one_the_other_is_refused_whole()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        byte[] one = ImportApi.FileOf(import.Row("Same Person", "same@example.test"), import.Row("Only One", "one@example.test"));
        byte[] two = ImportApi.FileOf(import.Row("Same Person", "SAME@example.test"), import.Row("Only Two", "two@example.test"));

        (ApiResult[] answers, int waiters) = await WhileCounterHeldAsync<ApiResult>(install, connectionString, 2, () =>
            [import.ImportAsync(sena, position, one), import.ImportAsync(mert, position, two)]);

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: both imports were seen waiting on the counter");
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
        ApiResult refused = answers.Single(a => a.Status == HttpStatusCode.Conflict);
        refused.Code.ShouldBe("import.rows-refused");
        refused.Json.GetProperty("refused").EnumerateArray().Single().GetProperty("code").GetString().ShouldBe("OnFile");
        (await import.CountsAsync()).ShouldBe((2, 2, 2, 2));
        (await import.Candidates.StoredByNameAsync("Same Person")).BusinessId.ShouldBe("A-0001");
    }

    [Fact]
    public async Task AC6_an_import_racing_a_close_lands_while_the_position_was_open_or_is_refused_whole_as_not_open()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        uint version = await install.Positions.VersionAsync(sena, position);
        Task<ApiResult> importing, closing;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM positions WHERE id = {position} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            importing = import.ImportAsync(sena, position, import.File(5));
            closing = install.Positions.ChangeStatusAsync(mert, position, "close", version);
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (importing.IsCompleted || closing.IsCompleted).ShouldBeFalse("the import and the close wait for the held position row");

            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: the import and the close were seen waiting on the row");
        ApiResult[] answers = await Task.WhenAll(importing, closing).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        answers[1].Status.ShouldBe(HttpStatusCode.OK, "a share lock never changes the position's version, so the close succeeds");
        (await install.StoredAsync(position)).Status.ShouldBe(PositionStatus.Closed);
        if (answers[0].Status == HttpStatusCode.Created)
        {
            (await import.CountsAsync()).ShouldBe((5, 5, 5, 5));
        }
        else
        {
            (answers[0].Status, answers[0].Code).ShouldBe((HttpStatusCode.Conflict, "applications.position-not-open"));
            (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
            (await import.AllEntriesAsync()).ShouldBe(0);
        }
    }
}
