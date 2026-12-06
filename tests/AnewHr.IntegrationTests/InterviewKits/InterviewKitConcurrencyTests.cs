using System.Net;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.InterviewKits;

/// <summary>
/// Spec 0018 under real concurrency on PostgreSQL (review round 1 M-3; plan amendment A-8). Two applications ask for
/// questions at once and both engine calls are open together. Two first scorecards by one author, and two kit additions
/// at 39 questions, start together behind a start barrier while the test holds the application's row; the test asserts
/// both requests were seen waiting (the race was hit — Known traps, spec 0004 L-a/F-1), then lets go: the application
/// lock (<c>FOR NO KEY UPDATE</c>) serializes them, so exactly one is recorded and the other is refused. Without that lock
/// both requests read "no scorecard yet" or "39 questions" and then only wait on the insert's foreign-key check, so both
/// are recorded — seen red in fix round 1 by planting the lock's removal (plan 0018, Build evidence, Fix round 1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class InterviewKitConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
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

    /// <summary>
    /// Holds the application's row <c>FOR UPDATE</c>, starts every request at once behind one start barrier, waits until all
    /// are seen waiting on a lock, then commits and answers what each request answered.
    /// </summary>
    private static async Task<(ApiResult[] Answers, int Waiters)> RaceAsync(MatchInstall install, Guid applicationId, params Func<Task<ApiResult>>[] requests)
    {
        await using var connection = new NpgsqlConnection(install.ConnectionString);
        await connection.OpenAsync(Ct);
        await using NpgsqlTransaction held = await connection.BeginTransactionAsync(Ct);
        await using (var hold = new NpgsqlCommand("SELECT 1 FROM applications WHERE id = @id FOR UPDATE", connection, held))
        {
            hold.Parameters.AddWithValue("id", applicationId);
            (await hold.ExecuteScalarAsync(Ct)).ShouldBe(1, "the application row is held");
        }

        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ApiResult>[] running = [.. requests.Select(request => Task.Run(async () =>
        {
            await go.Task;
            return await request();
        }, Ct))];
        go.SetResult();

        int waiters = await AwaitWaitersAsync(install.ConnectionString, requests.Length);
        running.ShouldAllBe(r => !r.IsCompleted, "every request waits for the held application row");
        await held.CommitAsync(Ct);
        return (await Task.WhenAll(running).WaitAsync(TimeSpan.FromSeconds(15), Ct), waiters);
    }

    [Fact]
    public async Task AC4_two_applications_ask_for_questions_at_the_same_time_and_both_are_answered()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready one = await install.ReadyAsync(sena);
        MatchInstall.Ready two = await install.ReadyAsync(sena);
        await install.AssessedAsync(sena, one.Application, KitApi.TwoUncertain);
        await install.AssessedAsync(sena, two.Application, KitApi.TwoUncertain);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var arrived = new SemaphoreSlim(0);
        install.Provider.DuringCall = async _ =>
        {
            arrived.Release();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct); // bounded: a break turns red, never hangs (VERIFY round 1 Info-1)
        };
        install.Provider.Script.Enqueue(KitApi.Questions);
        install.Provider.Script.Enqueue(KitApi.Questions);

        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ApiResult>[] asking = [.. new[] { one.Application, two.Application }.Select(application => Task.Run(async () =>
        {
            await go.Task;
            return await kits.SuggestAsync(sena, application);
        }, Ct))];
        go.SetResult();
        (await arrived.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBeTrue();
        (await arrived.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBeTrue("both engine calls are open together: the claim is per application");
        release.SetResult();

        ApiResult[] answers = await Task.WhenAll(asking).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.ShouldAllBe(a => a.Status == HttpStatusCode.OK, string.Join(" | ", answers.Select(a => a.Body)));
        (await kits.RunsAsync()).Select(r => r.ApplicationId).ShouldBe([one.Application, two.Application], ignoreOrder: true);
    }

    [Fact]
    public async Task AC7_two_first_scorecards_by_one_author_at_the_same_moment_record_one_and_the_other_is_changed_meanwhile()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Task<ApiResult> Submit() => kits.SubmitAsync(
            sena, ready.Application, kits.Today, null, (ready.CriterionIds[0], "NotCovered", null), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));

        (ApiResult[] answers, int waiters) = await RaceAsync(install, ready.Application, Submit, Submit);

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: both submissions waited for the application row");
        string bodies = string.Join(" | ", answers.Select(a => a.Body));
        answers.Count(a => a.Status == HttpStatusCode.OK).ShouldBe(1, bodies);
        answers.Single(a => a.Status != HttpStatusCode.OK).ShouldSatisfyAllConditions(
            a => a.Status.ShouldBe(HttpStatusCode.Conflict, bodies),
            a => a.Code.ShouldBe("kit.changed"));
        (await kits.ScorecardsAsync()).ShouldHaveSingleItem().ReplacesId.ShouldBeNull();
        (await kits.GetAsync(sena, ready.Application)).Json.GetProperty("scorecards").GetArrayLength().ShouldBe(1, "one shown scorecard");
    }

    [Fact]
    public async Task AC6_two_questions_added_at_the_same_moment_to_a_kit_of_39_record_one_and_the_other_is_kit_full()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        for (int i = 1; i <= 39; i++)
        {
            ApiResult added = await kits.AddAsync(sena, ready.Application, ready.CriterionIds[i % 3], $"Own interview question number {i}?");
            added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        }

        (ApiResult[] answers, int waiters) = await RaceAsync(
            install,
            ready.Application,
            () => kits.AddAsync(sena, ready.Application, ready.CriterionIds[0], "Which pipeline did you build first?"),
            () => kits.AddAsync(mert, ready.Application, ready.CriterionIds[1], "Which data role did you hold first?"));

        waiters.ShouldBeGreaterThanOrEqualTo(2, "the race was hit: both additions waited for the application row");
        string bodies = string.Join(" | ", answers.Select(a => a.Body));
        answers.Count(a => a.Status == HttpStatusCode.OK).ShouldBe(1, bodies);
        answers.Single(a => a.Status != HttpStatusCode.OK).ShouldSatisfyAllConditions(
            a => a.Status.ShouldBe(HttpStatusCode.Conflict, bodies),
            a => a.Code.ShouldBe("kit.full"));
        (await kits.KitQuestionsAsync()).Count.ShouldBe(40);
    }
}
