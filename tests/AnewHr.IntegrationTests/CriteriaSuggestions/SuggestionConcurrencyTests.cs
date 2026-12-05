using System.Net;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.CriteriaSuggestions;

/// <summary>
/// Spec 0014, AC-5 and AC-6 under concurrency on PostgreSQL. Each race holds the position's row the parallel decisions
/// queue on in a test transaction, starts the requests one at a time in a fixed order, each once the previous one waits
/// (so the queue order is deterministic, review round 1 L-2), and asserts all were seen waiting for it (the race was
/// hit); each sits next to a deterministic test of the same rule (SuggestionEndpointTests; Known traps, spec 0004
/// L-a/F-1). The engine call itself holds no row: a position opened while the engine works is seen when the answer is
/// stored.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SuggestionConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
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

    private static async Task<(ApiResult[] Answers, int Waiters)> RaceAsync(SuggestionInstall install, Guid id, params Func<Task<ApiResult>>[] start)
    {
        Task<ApiResult>[] requests;
        int waiters;
        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM positions WHERE id = {id} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            // One at a time, in the given order (review round 1, L-2): each request is started only once the previous one
            // is seen waiting for the row, so PostgreSQL queues them in that order and the outcome does not depend on
            // which request happens to reach the lock first under load.
            requests = new Task<ApiResult>[start.Length];
            waiters = 0;
            for (int i = 0; i < start.Length; i++)
            {
                requests[i] = start[i]();
                waiters = await AwaitWaitersAsync(install.ConnectionString, i + 1);
                waiters.ShouldBeGreaterThanOrEqualTo(i + 1, $"request {i + 1} is seen waiting for the held position row before the next starts");
            }

            requests.ShouldAllBe(r => !r.IsCompleted, "every request waits for the held position row");

            await held.CommitAsync(Ct);
        }

        return (await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(15), Ct), waiters);
    }

    [Theory]
    [InlineData("dismiss", "dismiss")]
    [InlineData("accept", "dismiss")]
    [InlineData("accept", "accept")]
    public async Task S0014_AC5_of_two_decisions_on_one_suggestion_at_the_same_moment_one_succeeds_and_the_other_is_already_decided(string first, string second)
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid suggestion = (await install.SuggestedAsync(sena, id, SuggestionInstall.Typical))[0];
        uint version = await install.Positions.VersionAsync(sena, id);
        Task<ApiResult> Decide(string kind, string token) =>
            kind == "accept" ? install.AcceptAsync(token, id, suggestion, version) : install.DismissAsync(token, id, suggestion);

        (ApiResult[] answers, int waiters) = await RaceAsync(install, id, () => Decide(first, sena), () => Decide(second, mert));

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: both decisions waited for the position row");
        answers.Count(a => a.Status == HttpStatusCode.OK).ShouldBe(1, string.Join(" | ", answers.Select(a => a.Body)));
        answers[0].Status.ShouldBe(HttpStatusCode.OK, "the first in the queue decides");
        answers.Single(a => a.Status != HttpStatusCode.OK).ShouldSatisfyAllConditions(
            a => a.Status.ShouldBe(HttpStatusCode.Conflict),
            a => a.Code.ShouldBe("criteria-suggestions.decided"));
        (await install.DecisionsAsync()).Count.ShouldBe(1);
        (await install.StoredCriteriaAsync(id)).Count.ShouldBeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task S0014_AC6_a_position_opened_while_the_engine_works_stores_no_answer_and_the_request_is_told_not_draft()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.DraftAsync(sena);
        var calling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        install.Provider.DuringCall = async _ =>
        {
            calling.TrySetResult();
            await release.Task;
        };
        install.Provider.Script.Enqueue(SuggestionInstall.Typical);

        Task<ApiResult> asking = install.SuggestAsync(sena, id);
        await calling.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        // The engine call holds no row and no transaction (B-85): opening the position goes through at once.
        ApiResult opened = await install.Positions.ChangeStatusAsync(mert, id, "open", await install.Positions.VersionAsync(mert, id)).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        release.SetResult();
        ApiResult asked = await asking.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        opened.Status.ShouldBe(HttpStatusCode.OK, opened.Body);
        (asked.Status, asked.Code).ShouldBe((HttpStatusCode.Conflict, "positions.not-draft"));
        (await install.RunsAsync()).ShouldBeEmpty();
        (await install.EngineCallsAsync()).Single().Outcome.ShouldBe(Domain.Engine.EngineOutcome.Succeeded);
    }

    [Fact]
    public async Task S0014_AC6_storing_an_answer_waits_for_a_decision_holding_the_position_and_then_replaces_what_is_left()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] first = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        install.Provider.Script.Enqueue(SuggestionInstall.Answer(("PostgreSQL in production", "required", "Interview.", "Solid experience with PostgreSQL in production.")));

        (ApiResult[] answers, int waiters) = await RaceAsync(install, id, () => install.DismissAsync(mert, id, first[0]), () => install.SuggestAsync(sena, id));

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: the decision and the store waited for the position row");
        answers.ShouldAllBe(a => a.Status == HttpStatusCode.OK); // the dismissal queued first, so it decided before the store replaced what was left
        SuggestionInstall.PendingTexts(await install.GetAsync(sena, id)).ShouldBe(["PostgreSQL in production"]);
        (await install.DecisionsAsync()).Single().SuggestionId.ShouldBe(first[0]);
    }
}
