using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0011, AC-6 and AC-7 through the API on PostgreSQL: the Hiring Manager row rule, the refused roles, and
/// another organization's ids answering "not found" to every role and action with nothing changed (S4, S5).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PipelineAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private sealed record Scene(PositionInstall Install, PipelineApi Pipeline, string Sena, Guid Own, Guid OwnApplication, Guid Foreign, Guid ForeignApplication);

    /// <summary>Hilal's position and Oya's position, each with one application in Interview.</summary>
    private static async Task<Scene> SceneAsync(PositionInstall install)
    {
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid own = await pipeline.OpenPositionAsync(sena, install.Hilal.Id);
        Guid foreign = await pipeline.OpenPositionAsync(sena, install.Oya.Id);
        Guid ownApplication = await pipeline.ApplicationAsync(sena, own, fullName: "First Person", email: "first@example.test");
        Guid foreignApplication = await pipeline.ApplicationAsync(sena, foreign, fullName: "Second Person", email: "second@example.test");
        await pipeline.MovedAsync(sena, ownApplication, ApplicationStage.Interview, "Rationale the hiring manager reads.");
        return new Scene(install, pipeline, sena, own, ownApplication, foreign, foreignApplication);
    }

    [Fact]
    public async Task AC6_the_positions_Hiring_Manager_reads_its_pipeline_and_the_application_with_its_rationales()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        Scene scene = await SceneAsync(install);
        string hilal = await install.TokenAsync("hilal@acme.test");

        ApiResult board = await scene.Pipeline.PipelineAsync(hilal, scene.Own);
        ApiResult application = await scene.Pipeline.GetAsync(hilal, scene.OwnApplication);

        board.Status.ShouldBe(HttpStatusCode.OK, board.Body);
        board.Json.GetProperty("applications").EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(scene.OwnApplication);
        application.Status.ShouldBe(HttpStatusCode.OK);
        application.Json.GetProperty("history")[1].GetProperty("rationale").GetString().ShouldBe("Rationale the hiring manager reads.");
    }

    [Fact]
    public async Task AC7_a_Hiring_Manager_gets_not_found_for_a_position_or_application_not_naming_them_exactly_as_for_an_unknown_id()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        Scene scene = await SceneAsync(install);
        string hilal = await install.TokenAsync("hilal@acme.test");

        ApiResult foreignBoard = await scene.Pipeline.PipelineAsync(hilal, scene.Foreign);
        ApiResult unknownBoard = await scene.Pipeline.PipelineAsync(hilal, Guid.NewGuid());
        ApiResult foreignApplication = await scene.Pipeline.GetAsync(hilal, scene.ForeignApplication);
        ApiResult unknownApplication = await scene.Pipeline.GetAsync(hilal, Guid.NewGuid());

        foreach (ApiResult answer in new[] { foreignBoard, unknownBoard, foreignApplication, unknownApplication })
        {
            (answer.Status, answer.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"));
        }

        WithoutTrace(foreignBoard).ShouldBe(WithoutTrace(unknownBoard));
        WithoutTrace(foreignApplication).ShouldBe(WithoutTrace(unknownApplication));
    }

    /// <summary>The answer without its per-request trace id: everything else must be the same.</summary>
    private static string WithoutTrace(ApiResult answer) => System.Text.RegularExpressions.Regex.Replace(answer.Body, "\"traceId\":\"[^\"]*\"", string.Empty);

    [Theory]
    [InlineData("hilal@acme.test")]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC7_a_Hiring_Manager_an_Administrator_and_an_Employee_are_refused_every_decision_and_nothing_changes(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        Scene scene = await SceneAsync(install);
        string token = await install.TokenAsync(email);
        uint version = await scene.Pipeline.VersionAsync(scene.Sena, scene.OwnApplication);
        var before = await scene.Pipeline.StateAsync(scene.OwnApplication);
        int entries = (await scene.Pipeline.EntriesAsync()).Count;

        ApiResult[] answers =
        [
            await scene.Pipeline.MoveAsync(token, scene.OwnApplication, "Offer", version),
            await scene.Pipeline.ArchiveAsync(token, scene.OwnApplication, "Other", version),
            await scene.Pipeline.RestoreAsync(token, scene.OwnApplication, version),
            await scene.Pipeline.MoveAsync(token, scene.OwnApplication, null, null, null), // refused before any validation
        ];

        answers.ShouldAllBe(a => a.Status == HttpStatusCode.Forbidden);
        (await scene.Pipeline.StateAsync(scene.OwnApplication)).ShouldBe(before);
        (await scene.Pipeline.EntriesAsync()).Count.ShouldBe(entries);
    }

    [Theory]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC7_an_Administrator_and_an_Employee_are_refused_the_pipeline_and_the_application(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        Scene scene = await SceneAsync(install);
        string token = await install.TokenAsync(email);

        (await scene.Pipeline.PipelineAsync(token, scene.Own)).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await scene.Pipeline.GetAsync(token, scene.OwnApplication)).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await scene.Pipeline.PipelineAsync(null, scene.Own)).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("gizem@globex.test")]
    [InlineData("gani@globex.test")]
    public async Task AC7_another_organizations_ids_answer_not_found_to_every_read_and_decision_and_nothing_changes(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        Scene scene = await SceneAsync(install);
        string token = await install.TokenAsync(email);
        uint version = await scene.Pipeline.VersionAsync(scene.Sena, scene.OwnApplication);
        var before = await scene.Pipeline.StateAsync(scene.OwnApplication);
        int entries = (await scene.Pipeline.EntriesAsync()).Count;
        bool hr = email.StartsWith("gizem", StringComparison.Ordinal);

        (await scene.Pipeline.PipelineAsync(token, scene.Own)).Code.ShouldBe("not-found");
        (await scene.Pipeline.GetAsync(token, scene.OwnApplication)).Code.ShouldBe("not-found");
        ApiResult[] decisions =
        [
            await scene.Pipeline.MoveAsync(token, scene.OwnApplication, "Offer", version),
            await scene.Pipeline.ArchiveAsync(token, scene.OwnApplication, "Other", version),
            await scene.Pipeline.RestoreAsync(token, scene.OwnApplication, version),
        ];

        // Globex's HR is refused by the row lookup (not found); Globex's Hiring Manager by role first (403).
        decisions.ShouldAllBe(a => a.Status == (hr ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden));
        (await scene.Pipeline.StateAsync(scene.OwnApplication)).ShouldBe(before);
        (await scene.Pipeline.EntriesAsync()).Count.ShouldBe(entries);
    }
}
