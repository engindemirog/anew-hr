using System.Net;
using System.Text;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0022, AC-8 through the API on PostgreSQL: the position's Hiring Manager, an Administrator and an Employee are
/// refused before the body is read (an unknown position answers them 403 too); a full-size body sent by them is never
/// parsed; a request without a token is unauthenticated. No refusal writes anything.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidateImportAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData("hilal@acme.test")]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC8_the_Hiring_Manager_an_Administrator_and_an_Employee_are_refused_before_the_body_is_read(string email)
    {
        var logs = new CapturingLoggerProvider();
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation(), logs);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        string token = await install.TokenAsync(email);
        byte[] full = Encoding.UTF8.GetBytes(ImportApi.Heading + "\n" + string.Join("\n", Enumerable.Repeat(import.Row("Distinctive Seeded", "seeded@example.test"), 20000)))[..(1024 * 1024)];

        ApiResult own = await import.ImportAsync(token, position, import.File(1));
        ApiResult unknown = await import.ImportAsync(token, Guid.NewGuid(), import.File(1));
        ApiResult large = await import.ImportAsync(token, position, full);

        foreach (ApiResult answer in new[] { own, unknown, large })
        {
            (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), answer.Body);
        }

        logs.Lines.ShouldNotContain(l => l.Contains("Candidate import file", StringComparison.Ordinal), "no file was read");
        logs.Lines.ShouldNotContain(l => l.Contains("Distinctive", StringComparison.Ordinal));
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
        (await import.AllEntriesAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task AC8_a_request_without_a_token_is_unauthenticated()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        (await import.ImportAsync(null, position, import.File(1))).Status.ShouldBe(HttpStatusCode.Unauthorized);
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }
}
