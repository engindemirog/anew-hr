using System.Net;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.MatchAssessments;

/// <summary>
/// Spec 0016, AC-4 and AC-8 under concurrency on PostgreSQL. The engine call is held open by the fake provider, so the
/// overlap is certain, not hoped for: a second request for the same application while the first runs is "already
/// running" and reaches no engine; two applications run side by side; a CV replaced or removed, the position closed or
/// the application archived while the engine works is seen when the answer is stored, and nothing is stored then
/// (criteria change only on a draft, spec 0009).
/// </summary>
[Trait("Category", "Integration")]
public sealed class MatchAssessmentConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Holds every engine call until <paramref name="release"/> completes, counting the calls that arrived.</summary>
    private static void Hold(MatchInstall install, TaskCompletionSource release, SemaphoreSlim arrived) =>
        install.Provider.DuringCall = async _ =>
        {
            arrived.Release();
            await release.Task;
        };

    [Fact]
    public async Task AC4_a_second_request_for_an_application_being_assessed_is_already_running_and_reaches_no_engine()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var arrived = new SemaphoreSlim(0);
        Hold(install, release, arrived);
        install.Provider.Script.Enqueue(MatchInstall.Typical);

        Task<ApiResult> first = install.AssessAsync(sena, ready.Application);
        (await arrived.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBeTrue("the first request reached the engine");
        ApiResult second = await install.AssessAsync(mert, ready.Application);
        release.SetResult();

        (second.Status, second.Code).ShouldBe((HttpStatusCode.Conflict, "match.running"));
        (await first.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.OK);
        install.Provider.Calls.ShouldBe(1);
        (await install.StoredAsync()).Count.ShouldBe(1);
        (await install.EngineCallsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC4_two_applications_are_assessed_at_the_same_time()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready one = await install.ReadyAsync(sena);
        MatchInstall.Ready two = await install.ReadyAsync(sena);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var arrived = new SemaphoreSlim(0);
        Hold(install, release, arrived);
        install.Provider.Script.Enqueue(MatchInstall.Typical);
        install.Provider.Script.Enqueue(MatchInstall.Typical);

        Task<ApiResult> first = install.AssessAsync(sena, one.Application);
        Task<ApiResult> second = install.AssessAsync(sena, two.Application);
        (await arrived.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBeTrue();
        (await arrived.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBeTrue("both calls are open together");
        release.SetResult();

        (await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldAllBe(r => r.Status == HttpStatusCode.OK);
        (await install.StoredAsync()).Select(a => a.ApplicationId).ShouldBe([one.Application, two.Application], ignoreOrder: true);
    }

    [Theory]
    [InlineData("replace")]
    [InlineData("remove")]
    [InlineData("close")]
    [InlineData("archive")]
    public async Task AC8_a_CV_or_application_changed_while_the_engine_works_is_changed_meanwhile_and_nothing_is_stored(string change)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var arrived = new SemaphoreSlim(0);
        Hold(install, release, arrived);
        install.Provider.Script.Enqueue(MatchInstall.Typical);

        Task<ApiResult> assessing = install.AssessAsync(sena, ready.Application);
        (await arrived.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBeTrue();
        switch (change)
        {
            case "replace":
                (await install.Cvs.ReplaceAsync(sena, ready.Candidate, ready.Cv!.Value, SyntheticCvs.TurkishPdf())).Status.ShouldBe(HttpStatusCode.OK);
                break;
            case "remove":
                (await install.Cvs.RemoveAsync(sena, ready.Candidate, ready.Cv!.Value)).Status.ShouldBe(HttpStatusCode.OK);
                break;
            case "close":
                (await install.Positions.Positions.ChangeStatusAsync(sena, ready.Position, "close", await install.Positions.Positions.VersionAsync(sena, ready.Position)))
                    .Status.ShouldBe(HttpStatusCode.OK);
                break;
            default:
                await install.Pipeline.ArchivedAsync(sena, ready.Application);
                break;
        }

        release.SetResult();
        ApiResult refused = await assessing.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "match.changed"));
        (await install.StoredAsync()).ShouldBeEmpty();
        (await install.EvidenceAsync()).ShouldBeEmpty();
        (await install.EngineCallsAsync()).Count.ShouldBe(1, "the call itself is recorded");
    }
}
