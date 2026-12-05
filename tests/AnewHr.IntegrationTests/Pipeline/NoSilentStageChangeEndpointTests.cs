using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0011, AC-5 (BR-01, S1): nothing but a human decision changes an application's stage or archive state — not
/// closing or reopening its position, not a consent change, not a retention end passing, not time.
/// </summary>
[Trait("Category", "Integration")]
public sealed class NoSilentStageChangeEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC5_closing_reopening_a_consent_change_and_a_passing_retention_end_change_no_application()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid inInterview = await pipeline.ApplicationAsync(sena, position, fullName: "First Person", email: "first@example.test", retentionEndsOn: CandidateApi.Iso(pipeline.Candidates.Today.AddDays(2)));
        Guid archived = await pipeline.ApplicationAsync(sena, position, fullName: "Second Person", email: "second@example.test");
        Guid inScreening = await pipeline.ApplicationAsync(sena, position, fullName: "Third Person", email: "third@example.test");
        await pipeline.MovedAsync(sena, inInterview, ApplicationStage.Interview);
        await pipeline.ArchivedAsync(sena, archived, ArchiveReason.NoResponse);
        Guid[] ids = [inInterview, archived, inScreening];
        var before = await Task.WhenAll(ids.Select(pipeline.StateAsync));
        int entries = (await pipeline.EntriesAsync()).Count;

        (await install.Positions.ChangeStatusAsync(sena, position, "close", await install.Positions.VersionAsync(sena, position))).Status.ShouldBe(HttpStatusCode.OK);
        (await Task.WhenAll(ids.Select(pipeline.StateAsync))).ShouldBe(before);
        (await install.Positions.ChangeStatusAsync(sena, position, "reopen", await install.Positions.VersionAsync(sena, position))).Status.ShouldBe(HttpStatusCode.OK);
        (await Task.WhenAll(ids.Select(pipeline.StateAsync))).ShouldBe(before);

        Guid candidate = (await pipeline.StoredAsync(inInterview)).CandidateId;
        (await pipeline.Candidates.ConsentAsync(sena, candidate, "Withdrawn", CandidateApi.Iso(pipeline.Candidates.Today), await pipeline.Candidates.VersionAsync(sena, candidate))).Status.ShouldBe(HttpStatusCode.OK);
        (await Task.WhenAll(ids.Select(pipeline.StateAsync))).ShouldBe(before);

        install.Clock.Advance(TimeSpan.FromDays(30)); // the first candidate's retention end passes; time goes by for all
        sena = await install.TokenAsync("sena@acme.test");
        (await pipeline.GetAsync(sena, inInterview)).Json.GetProperty("retentionEnded").GetBoolean().ShouldBeTrue();
        (await pipeline.PipelineAsync(sena, position)).Status.ShouldBe(HttpStatusCode.OK);

        (await Task.WhenAll(ids.Select(pipeline.StateAsync))).ShouldBe(before);
        (await pipeline.EntriesAsync()).Count.ShouldBe(entries);
    }
}
