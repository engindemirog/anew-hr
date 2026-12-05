using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0011, AC-5 under concurrency on PostgreSQL. Each race holds the application row the parallel decisions
/// contend for in a test transaction, asserts both were seen waiting for it (the race was hit), and sits next to
/// a deterministic test of the same rule (PipelinePersistenceTests; Known traps, spec 0004 L-a/F-1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PipelineConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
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

    [Fact]
    public async Task AC5_a_decision_from_an_outdated_view_is_refused_as_changed_meanwhile_and_the_other_decision_stays()
    {
        // Deterministic: Sena and Mert load the application; Mert moves it, then Sena archives what she loaded.
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        uint loaded = await pipeline.VersionAsync(sena, id);

        (await pipeline.MoveAsync(mert, id, "Interview", loaded)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await pipeline.ArchiveAsync(sena, id, "Other", loaded);
        ApiResult refusedMove = await pipeline.MoveAsync(sena, id, "Interview", loaded);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "applications.changed"));
        refusedMove.Code.ShouldBe("applications.changed");
        (await pipeline.StoredAsync(id)).ShouldSatisfyAllConditions(a => a.Stage.ShouldBe(ApplicationStage.Interview), a => a.IsArchived.ShouldBeFalse());
        (await pipeline.EntriesAsync()).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("move", "move")]
    [InlineData("move", "archive")]
    public async Task AC5_two_decisions_on_one_application_at_the_same_moment_exactly_one_succeeds_and_writes_one_entry(string first, string second)
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));
        uint loaded = await pipeline.VersionAsync(sena, id);
        Task<ApiResult> Decide(string kind, string token) =>
            kind == "move" ? pipeline.MoveAsync(token, id, "Interview", loaded) : pipeline.ArchiveAsync(token, id, "Other", loaded);
        Task<ApiResult> one, other;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM applications WHERE id = {id} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            one = Decide(first, sena);
            other = Decide(second, mert);
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (one.IsCompleted || other.IsCompleted).ShouldBeFalse("both decisions wait for the held application row");

            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both decisions were seen waiting on the row");
        ApiResult[] answers = await Task.WhenAll(one, other).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("applications.changed");
        (await pipeline.EntriesAsync()).Count.ShouldBe(1);
        (await pipeline.RationalesAsync()).Count.ShouldBe(1);
    }
}
