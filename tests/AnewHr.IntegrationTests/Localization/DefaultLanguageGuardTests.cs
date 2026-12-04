using System.Net;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Localization;

/// <summary>
/// Spec 0006, AC-6: the organization always keeps exactly one default that is not removed. The
/// deterministic tests hold the organization's lock in a transaction of their own, as the other
/// Administrator's change does, and prove that the API waits for it and then reads afresh (lessons of
/// spec 0004, L-a and F-1; docs/conventions.md). The parallel test adds the real race.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DefaultLanguageGuardTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Row(string Tag, bool IsDefault, bool Removed);

    private static Task<List<Row>> RowsAsync(AnewHrApiFactory factory) =>
        TestTenants.QueryAsync(factory, c => c.Languages.IgnoreQueryFilters().AsNoTracking()
            .OrderBy(l => l.Tag).Select(l => new Row(l.Tag, l.IsDefault, l.RemovedAt != null)).ToListAsync(Ct));

    private static async Task ShouldHaveOneDefaultNotRemovedAsync(AnewHrApiFactory factory, string because)
    {
        List<Row> rows = await RowsAsync(factory);
        rows.Count(r => r.IsDefault).ShouldBe(1, because);
        rows.Single(r => r.IsDefault).Removed.ShouldBeFalse(because);
    }

    /// <summary>Runs <paramref name="otherChange"/> as the other Administrator's transaction, holding the organization lock, while the API acts.</summary>
    private static async Task<ApiResult> WhileTheOtherChangeHoldsTheLockAsync(LanguageTestInstall install, string otherChange, Func<Task<ApiResult>> apiCall)
    {
        Task<ApiResult> answer;
        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction other = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {install.TenantId} FOR UPDATE", Ct);
            await context.Database.ExecuteSqlRawAsync(otherChange, Ct);

            answer = apiCall();
            await Task.WhenAny(answer, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
            answer.IsCompleted.ShouldBeFalse("the API must wait for the organization lock the other change holds");

            await other.CommitAsync(Ct);
        }

        return await answer.WaitAsync(TimeSpan.FromSeconds(15), Ct);
    }

    [Fact]
    public async Task A_removal_waits_for_a_change_of_default_then_refuses_the_new_default()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");

        ApiResult answer = await WhileTheOtherChangeHoldsTheLockAsync(
            install,
            "UPDATE languages SET is_default = FALSE; UPDATE languages SET is_default = TRUE WHERE tag = 'de'", // the other Administrator makes Deutsch the default
            () => install.Api.RemoveLanguageAsync(install.Admin, "de"));

        answer.Status.ShouldBe(HttpStatusCode.Conflict);
        answer.Code.ShouldBe("languages.default-or-english");
        await ShouldHaveOneDefaultNotRemovedAsync(install.Factory, "after the removal");
        (await RowsAsync(install.Factory)).Single(r => r.Tag == "de").ShouldBe(new Row("de", true, false));
    }

    [Fact]
    public async Task A_change_of_default_waits_for_a_removal_then_finds_the_language_gone()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");

        ApiResult answer = await WhileTheOtherChangeHoldsTheLockAsync(
            install,
            "UPDATE languages SET removed_at = now() WHERE tag = 'de'", // the other Administrator removes Deutsch
            () => install.Api.MakeDefaultAsync(install.Admin, "de"));

        answer.Status.ShouldBe(HttpStatusCode.NotFound);
        await ShouldHaveOneDefaultNotRemovedAsync(install.Factory, "after the change of default");
        (await RowsAsync(install.Factory)).Single(r => r.IsDefault).Tag.ShouldBe("en");
    }

    [Fact]
    public async Task Removing_the_old_default_waits_for_the_new_default_then_goes_ahead()
    {
        // The spec's case: Türkçe is the default; one Administrator makes Deutsch the default while another removes Türkçe.
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        await install.Api.MakeDefaultAsync(install.Admin, "tr");

        ApiResult answer = await WhileTheOtherChangeHoldsTheLockAsync(
            install,
            "UPDATE languages SET is_default = FALSE; UPDATE languages SET is_default = TRUE WHERE tag = 'de'",
            () => install.Api.RemoveLanguageAsync(install.Admin, "tr"));

        answer.Status.ShouldBe(HttpStatusCode.NoContent);
        await ShouldHaveOneDefaultNotRemovedAsync(install.Factory, "after removing the old default");
        (await RowsAsync(install.Factory)).Single(r => r.IsDefault).Tag.ShouldBe("de");
    }

    [Fact]
    public async Task Make_default_and_remove_old_default_in_parallel_leave_one_default()
    {
        // Several rounds, each from the same start; one round may not overlap at all (0005 review round 1, L-2).
        // Odd rounds are the spec's case (Türkçe the default: make Deutsch default ‖ remove Türkçe); even rounds
        // aim both at Deutsch (make it default ‖ remove it), the order in which a missing lock loses the default.
        const int Rounds = 16;
        string connectionString = postgres.NewInstallation();
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(connectionString);
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        await using var watcher = new NpgsqlConnection(connectionString);
        await watcher.OpenAsync(Ct);
        var outcomes = new List<string>();
        int roundsWithAWaiter = 0;

        for (int round = 0; round < Rounds; round++)
        {
            bool specCase = round % 2 == 1;
            string startDefault = specCase ? "tr" : "en";
            await TestTenants.QueryAsync(install.Factory, c => c.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE languages SET removed_at = NULL, is_default = FALSE; UPDATE languages SET is_default = TRUE WHERE tag = {startDefault}", Ct));

            using var start = new Barrier(2);
            Task<ApiResult[]> both = Task.WhenAll(
                Task.Run(() => { start.SignalAndWait(Ct); return install.Api.MakeDefaultAsync(install.Admin, "de"); }, Ct),
                Task.Run(() => { start.SignalAndWait(Ct); return install.Api.RemoveLanguageAsync(install.Admin, specCase ? "tr" : "de"); }, Ct));
            if (await SawALockWaitAsync(watcher, both))
            {
                roundsWithAWaiter++;
            }

            ApiResult[] answers = await both;

            await ShouldHaveOneDefaultNotRemovedAsync(install.Factory, $"round {round}");
            answers.ShouldAllBe(a => a.Status == HttpStatusCode.NoContent || a.Status == HttpStatusCode.Conflict || a.Status == HttpStatusCode.NotFound, $"round {round}");
            if (!specCase)
            {
                // Exactly one of the two goes ahead; which one tells the order the database ran them in.
                answers.Count(a => a.Status == HttpStatusCode.NoContent).ShouldBe(1, $"round {round}");
                outcomes.Add(answers[0].Status == HttpStatusCode.NoContent ? "default first" : "removal first");
            }
        }

        // The overlap itself (review round 1, L-2): in at least one round a third connection saw one request
        // waiting for a lock the other held. Both orders were met as well.
        roundsWithAWaiter.ShouldBeGreaterThan(0, "no round saw one request wait for the other's lock");
        outcomes.ShouldContain("default first", "the change of default never went first");
        outcomes.ShouldContain("removal first", "the removal never went first");
        TestContext.Current.TestOutputHelper?.WriteLine($"{roundsWithAWaiter}/{Rounds} rounds with a waiter; {string.Join(", ", outcomes)}");
    }

    /// <summary>Polls this database from its own connection until the requests end: did a session wait for a lock?</summary>
    private static async Task<bool> SawALockWaitAsync(NpgsqlConnection watcher, Task requests)
    {
        await using var waiting = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock')", watcher);
        await waiting.PrepareAsync(Ct);
        bool seen = false;
        while (!requests.IsCompleted)
        {
            seen |= (bool)(await waiting.ExecuteScalarAsync(Ct))!;
        }

        return seen;
    }
}
