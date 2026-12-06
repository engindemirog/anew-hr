using System.Net;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0021, AC-5 and AC-6 through the API on PostgreSQL (S4, S5): the position's Hiring Manager, an Administrator and
/// an Employee are refused before any lookup (an unknown id answers them 403 too); another organization's position and
/// an unknown one answer "not found" to HR exactly alike; a separator other than comma or semicolon is refused. No
/// refusal sends a file or appends an entry.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PipelineExportAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static void ShouldSendNoFile(ExportResult answer)
    {
        answer.ContentType.ShouldNotBeNull().ShouldStartWith("application/problem+json");
        (answer.FileName, answer.Rows, answer.LeftOut).ShouldBe((null, null, null));
    }

    [Theory]
    [InlineData("hilal@acme.test")]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC6_the_positions_Hiring_Manager_an_Administrator_and_an_Employee_are_refused_before_any_lookup(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var export = new ExportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena, install.Hilal.Id);
        await pipeline.ApplicationAsync(sena, position);
        string token = await install.TokenAsync(email);
        int before = await export.AllEntriesAsync();

        ExportResult own = await export.ExportAsync(token, position);
        ExportResult unknown = await export.ExportAsync(token, Guid.NewGuid());
        ExportResult invalid = await export.ExportAsync(token, position, "Tab");

        foreach (ExportResult answer in new[] { own, unknown, invalid })
        {
            (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"));
            ShouldSendNoFile(answer);
        }

        (await export.AllEntriesAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task AC6_the_Hiring_Manager_still_reads_the_board_the_export_is_refused_on()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena, install.Hilal.Id);
        await pipeline.ApplicationAsync(sena, position);
        string hilal = await install.TokenAsync("hilal@acme.test");

        (await pipeline.PipelineAsync(hilal, position)).Status.ShouldBe(HttpStatusCode.OK);
        (await new ExportApi(install).ExportAsync(hilal, position)).Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("sena@acme.test")]
    [InlineData("mert@acme.test")]
    public async Task AC6_another_organizations_position_and_an_unknown_id_answer_not_found_alike_to_HR(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var export = new ExportApi(install);
        string gizem = await install.TokenAsync("gizem@globex.test");
        Guid foreign = await install.Positions.InStatusAsync(gizem, Domain.Recruiting.PositionStatus.Open, install.GlobexHiringManager.Id);
        await pipeline.ApplicationAsync(gizem, foreign, fullName: "Globex Person", email: "globex@example.test");
        string token = await install.TokenAsync(email);
        int before = await export.AllEntriesAsync();

        ExportResult other = await export.ExportAsync(token, foreign);
        ExportResult unknown = await export.ExportAsync(token, Guid.NewGuid());

        foreach (ExportResult answer in new[] { other, unknown })
        {
            (answer.Status, answer.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"));
            ShouldSendNoFile(answer);
        }

        WithoutTrace(other).ShouldBe(WithoutTrace(unknown));
        (await export.AllEntriesAsync()).ShouldBe(before);
    }

    [Theory]
    [InlineData("Tab")]
    [InlineData("comma")]
    [InlineData(",")]
    [InlineData("")]
    [InlineData(null)]
    public async Task AC6_a_separator_other_than_comma_or_semicolon_is_refused_and_appends_nothing(string? separator)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var export = new ExportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        await pipeline.ApplicationAsync(sena, position);
        int before = await export.AllEntriesAsync();

        ExportResult refused = await export.ExportAsync(sena, position, separator);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"));
        ShouldSendNoFile(refused);
        (await export.AllEntriesAsync()).ShouldBe(before);
    }

    /// <summary>The answer without its per-request trace id: everything else must be the same.</summary>
    private static string WithoutTrace(ExportResult answer) =>
        System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(answer.Body), "\"traceId\":\"[^\"]*\"", string.Empty);
}
