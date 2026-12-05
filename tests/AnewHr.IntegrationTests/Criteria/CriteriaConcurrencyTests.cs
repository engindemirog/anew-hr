using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Criteria;

/// <summary>
/// Spec 0009, AC-5 on PostgreSQL: a criteria change based on an outdated view of the position is refused as
/// "changed meanwhile" whatever changed it (a criteria change, an edit, a status change), and the other change
/// stays. Each parallel race holds the position's row in a test transaction, asserts both requests were seen
/// waiting for it (the race was hit), and sits next to the deterministic tests (Known traps, spec 0004 L-a/F-1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class CriteriaConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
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

    /// <summary>Holds the position's row in a test transaction while <paramref name="start"/> sends the parallel requests.</summary>
    private static async Task<(ApiResult[] Answers, int Waiters)> RaceAsync(PositionInstall install, string connectionString, Guid id, params Func<Task<ApiResult>>[] start)
    {
        Task<ApiResult>[] requests;
        int waiters;
        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM positions WHERE id = {id} AND tenant_id = {install.AcmeId} FOR UPDATE", Ct);

            requests = [.. start.Select(s => s())];
            waiters = await AwaitWaitersAsync(connectionString, requests.Length);
            requests.ShouldAllBe(r => !r.IsCompleted, "every request waits for the held position row");

            await held.CommitAsync(Ct);
        }

        return (await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(15), Ct), waiters);
    }

    [Fact]
    public async Task AC5_a_criteria_change_after_another_criteria_change_from_the_same_view_is_refused_and_the_other_stays()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B");
        uint view = await install.Positions.VersionAsync(sena, id);

        (await install.Positions.MoveCriterionAsync(mert, id, criteria[1], "up", view)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await install.Positions.EditCriterionAsync(sena, id, criteria[0], view, "Sena's text");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe(["B", "A"]);
    }

    [Fact]
    public async Task AC5_a_criteria_change_from_a_view_before_a_position_edit_is_refused_and_the_edit_stays()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint view = await install.Positions.VersionAsync(sena, id);

        (await install.Positions.EditAsync(mert, id, view, title: "Mert's title")).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await install.Positions.AddCriterionAsync(sena, id, view, "A");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.StoredAsync(id)).Title.ShouldBe("Mert's title");
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_a_position_edit_from_a_view_before_a_criteria_change_is_refused_too()
    {
        // Plan 0009, Risks (side effect on 0008): the criteria are part of the position.
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint view = await install.Positions.VersionAsync(sena, id);

        (await install.Positions.AddCriterionAsync(mert, id, view, "A")).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await install.Positions.EditAsync(sena, id, view, title: "Sena's title");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.StoredAsync(id)).Title.ShouldBe("Backend Developer");
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe(["A"]);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("close")]
    public async Task AC5_a_criteria_change_from_a_view_before_a_status_change_is_refused_as_changed_meanwhile(string change)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B");
        uint view = await install.Positions.VersionAsync(sena, id);

        (await install.Positions.ChangeStatusAsync(mert, id, change, view)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult refused = await install.Positions.RemoveCriterionAsync(sena, id, criteria[0], view);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.StoredAsync(id)).Status.ShouldBe(change == "open" ? PositionStatus.Open : PositionStatus.Closed);
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe(["A", "B"]);
    }

    [Fact]
    public async Task AC5_two_criteria_additions_at_the_same_moment_exactly_one_succeeds_the_other_is_changed_meanwhile()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint view = await install.Positions.VersionAsync(sena, id);

        (ApiResult[] answers, int waiters) = await RaceAsync(
            install,
            connectionString,
            id,
            () => install.Positions.AddCriterionAsync(sena, id, view, "Sena's"),
            () => install.Positions.AddCriterionAsync(mert, id, view, "Mert's"));

        waiters.ShouldBe(2, "the race was hit: both additions were seen waiting on the position row");
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("positions.changed");
        string winner = answers[0].Status == HttpStatusCode.OK ? "Sena's" : "Mert's";
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe([winner]);
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC5_a_criteria_addition_and_opening_at_the_same_moment_exactly_one_succeeds_the_other_is_changed_meanwhile()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        uint view = await install.Positions.VersionAsync(sena, id);

        (ApiResult[] answers, int waiters) = await RaceAsync(
            install,
            connectionString,
            id,
            () => install.Positions.AddCriterionAsync(sena, id, view, "Late criterion"),
            () => install.Positions.ChangeStatusAsync(mert, id, "open", view));

        waiters.ShouldBe(2, "the race was hit: the addition and the opening were seen waiting on the position row");
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("positions.changed");
        bool added = answers[0].Status == HttpStatusCode.OK;
        (await install.StoredAsync(id)).Status.ShouldBe(added ? PositionStatus.Draft : PositionStatus.Open);
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe(added ? ["Late criterion"] : []);
        (await install.CriterionRecordsAsync(id)).Count.ShouldBe(added ? 1 : 0);
    }

    [Fact]
    public async Task AC5_a_move_and_a_removal_at_the_same_moment_exactly_one_succeeds_and_the_order_stays_dense()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B", "C");
        uint view = await install.Positions.VersionAsync(sena, id);

        (ApiResult[] answers, int waiters) = await RaceAsync(
            install,
            connectionString,
            id,
            () => install.Positions.MoveCriterionAsync(sena, id, criteria[2], "up", view),
            () => install.Positions.RemoveCriterionAsync(mert, id, criteria[0], view));

        waiters.ShouldBe(2, "the race was hit: both changes were seen waiting on the position row");
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        string[] texts = await install.Positions.CriterionTextsAsync(sena, id);
        texts.ShouldBe(answers[0].Status == HttpStatusCode.OK ? ["A", "C", "B"] : ["B", "C"]);
        (await install.StoredCriteriaAsync(id)).Where(c => !c.IsRemoved).Select(c => c.SortOrder).Order().ShouldBe(Enumerable.Range(1, texts.Length));
    }
}
