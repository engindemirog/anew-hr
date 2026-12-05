using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0010, AC-8 (S4, S5): only HR sees candidates; Administrators and Employees are refused a position's
/// applications too; another organization's candidate or position is not found for every action, and nothing changes.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidateAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    /// <summary>Every candidate request, in the shape the web app sends it.</summary>
    private static IEnumerable<(string Name, Func<CandidateApi, string, Guid, Guid, Task<ApiResult>> Send)> EveryCandidateRequest(uint version) =>
    [
        ("list", (api, token, _, _) => api.ListAsync(token)),
        ("record", (api, token, id, _) => api.GetAsync(token, id)),
        ("new candidate", (api, token, _, _) => api.RecordAsync(token)),
        ("consent change", (api, token, id, _) => api.ConsentAsync(token, id, "Withdrawn", CandidateApi.Iso(api.Today), version)),
        ("add to position", (api, token, id, position) => api.AddApplicationAsync(token, id, position)),
    ];

    private static async Task<(PositionInstall Install, CandidateApi Candidates, Guid Candidate, Guid Position, uint Version)> SeedAsync(string connectionString)
    {
        PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid candidate = await candidates.RecordedAsync(sena);
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open, install.Hilal.Id);
        return (install, candidates, candidate, position, await candidates.VersionAsync(sena, candidate));
    }

    private static async Task NothingChangedAsync(CandidateApi candidates, Guid candidate)
    {
        (await candidates.CandidateCountAsync()).ShouldBe(1);
        (await candidates.StoredAsync(candidate)).ConsentStatus.ShouldBe(ConsentStatus.Given);
        (await candidates.ApplicationsAsync()).ShouldBeEmpty();
        (await candidates.CandidateRecordsAsync()).Count.ShouldBe(1);
        (await candidates.ApplicationRecordsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("hilal@acme.test")]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC8_a_hiring_manager_an_administrator_and_an_employee_are_refused_every_candidate_request(string email)
    {
        (PositionInstall install, CandidateApi candidates, Guid candidate, Guid position, uint version) = await SeedAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string token = await install.TokenAsync(email);

        foreach ((string name, Func<CandidateApi, string, Guid, Guid, Task<ApiResult>> send) in EveryCandidateRequest(version))
        {
            ApiResult refused = await send(candidates, token, candidate, position);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), name);
            refused.Body.ShouldNotContain("Ayşe");
        }

        await NothingChangedAsync(candidates, candidate);
    }

    [Theory]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC8_an_administrator_and_an_employee_are_refused_a_positions_applications(string email)
    {
        (PositionInstall install, CandidateApi candidates, _, Guid position, _) = await SeedAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;

        ApiResult refused = await candidates.PositionApplicationsAsync(await install.TokenAsync(email), position);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"));
    }

    [Fact]
    public async Task AC8_another_organizations_candidate_and_position_are_not_found_for_every_action_and_nothing_changes()
    {
        (PositionInstall install, CandidateApi candidates, Guid acmeCandidate, Guid acmePosition, uint version) = await SeedAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string gizem = await install.TokenAsync("gizem@globex.test");
        string gani = await install.TokenAsync("gani@globex.test");
        Guid globexCandidate = await candidates.RecordedAsync(gizem, fullName: "Globex person");
        Guid globexPosition = await install.Positions.InStatusAsync(gizem, PositionStatus.Open, install.GlobexHiringManager.Id);

        (await candidates.GetAsync(gizem, acmeCandidate)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await candidates.ConsentAsync(gizem, acmeCandidate, "Withdrawn", CandidateApi.Iso(candidates.Today), version)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await candidates.AddApplicationAsync(gizem, acmeCandidate, globexPosition)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await candidates.AddApplicationAsync(gizem, globexCandidate, acmePosition)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await candidates.PositionApplicationsAsync(gizem, acmePosition)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await candidates.PositionApplicationsAsync(gani, acmePosition)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await candidates.ListAsync(gizem)).Json.GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ShouldBe([globexCandidate]);

        (await candidates.StoredAsync(acmeCandidate)).ConsentStatus.ShouldBe(ConsentStatus.Given);
        (await candidates.ApplicationsAsync()).ShouldBeEmpty();
        (await candidates.CandidateRecordsAsync()).Count.ShouldBe(2); // the two creations only
        (await candidates.ApplicationRecordsAsync()).ShouldBeEmpty();
    }
}
