using System.Net;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Criteria;

/// <summary>
/// Spec 0009, AC-6 and AC-7 through the API: the Hiring Manager reads the criteria of the positions naming
/// them and changes nothing; Administrators and Employees are refused everything; another organization's
/// position or criterion, and a criterion sent with another position, are not found and nothing changes.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CriteriaAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Text = "Backend experience";

    /// <summary>The four criteria changes, each sent with the given position, criterion and version.</summary>
    private static IEnumerable<(string Name, Func<PositionApi, string, Guid, Guid, uint, Task<ApiResult>> Send)> EveryChange() =>
    [
        ("add", (api, token, position, _, version) => api.AddCriterionAsync(token, position, version, "Another")),
        ("edit", (api, token, position, criterion, version) => api.EditCriterionAsync(token, position, criterion, version)),
        ("move", (api, token, position, criterion, version) => api.MoveCriterionAsync(token, position, criterion, "down", version)),
        ("remove", (api, token, position, criterion, version) => api.RemoveCriterionAsync(token, position, criterion, version)),
    ];

    /// <summary>The answer without its per-request trace id.</summary>
    private static string WithoutTrace(string body) => System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", string.Empty);

    [Theory]
    [InlineData(PositionStatus.Draft)]
    [InlineData(PositionStatus.Open)]
    [InlineData(PositionStatus.Closed)]
    public async Task AC6_a_hiring_manager_sees_the_criteria_in_order_of_a_position_naming_them_whatever_its_status(PositionStatus status)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        Guid[] criteria = await install.Positions.WithCriteriaAsync(sena, id, "A", "B", "C");
        (await install.Positions.MoveCriterionAsync(sena, id, criteria[2], "up", await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);
        if (status != PositionStatus.Draft)
        {
            (await install.Positions.ChangeStatusAsync(sena, id, status == PositionStatus.Open ? "open" : "close", await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);
        }

        ApiResult details = await install.Positions.GetAsync(hilal, id);

        details.Status.ShouldBe(HttpStatusCode.OK);
        details.Json.GetProperty("criteria").EnumerateArray()
            .Select(c => (c.GetProperty("text").GetString(), c.GetProperty("type").GetString(), c.GetProperty("note").GetString()))
            .ShouldBe([("A", "Required", "CV, experience section"), ("C", "Required", "CV, experience section"), ("B", "Required", "CV, experience section")]);
    }

    [Fact]
    public async Task AC6_a_hiring_manager_is_refused_every_criteria_change_even_on_their_own_draft()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        Guid criterion = (await install.Positions.WithCriteriaAsync(sena, id, Text, "Second"))[0];
        uint version = await install.Positions.VersionAsync(sena, id);

        foreach ((string name, Func<PositionApi, string, Guid, Guid, uint, Task<ApiResult>> send) in EveryChange())
        {
            ApiResult refused = await send(install.Positions, hilal, id, criterion, version);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), name);
        }

        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe([Text, "Second"]);
        (await install.Positions.VersionAsync(sena, id)).ShouldBe(version);
        (await install.CriterionRecordsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC6_on_any_other_position_a_hiring_manager_gets_not_found_exactly_as_for_an_unknown_id()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid oyas = await install.Positions.CreatedAsync(sena, install.Oya.Id);
        await install.Positions.WithCriteriaAsync(sena, oyas, Text);

        ApiResult hidden = await install.Positions.GetAsync(hilal, oyas);
        ApiResult unknown = await install.Positions.GetAsync(hilal, Guid.NewGuid());

        (hidden.Status, hidden.Code, WithoutTrace(hidden.Body)).ShouldBe((HttpStatusCode.NotFound, "not-found", WithoutTrace(unknown.Body)));
        hidden.Body.ShouldNotContain(Text);
    }

    [Theory]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC7_an_administrator_and_an_employee_are_refused_every_criteria_request(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string token = await install.TokenAsync(email);
        Guid id = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        Guid criterion = (await install.Positions.WithCriteriaAsync(sena, id, Text, "Second"))[0];
        uint version = await install.Positions.VersionAsync(sena, id);

        ApiResult read = await install.Positions.GetAsync(token, id);
        (read.Status, read.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), "read");
        foreach ((string name, Func<PositionApi, string, Guid, Guid, uint, Task<ApiResult>> send) in EveryChange())
        {
            ApiResult refused = await send(install.Positions, token, id, criterion, version);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), name);
        }

        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe([Text, "Second"]);
        (await install.CriterionRecordsAsync()).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("gizem@globex.test")]
    [InlineData("gani@globex.test")]
    public async Task AC7_another_organizations_position_or_criterion_is_not_found_for_every_action_and_nothing_changes(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        string other = await install.TokenAsync(email);
        Guid acmes = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        Guid acmeCriterion = (await install.Positions.WithCriteriaAsync(sena, acmes, Text, "Second"))[0];
        uint acmeVersion = await install.Positions.VersionAsync(sena, acmes);
        Guid globexs = await install.Positions.CreatedAsync(gizem, install.GlobexHiringManager.Id);
        await install.Positions.WithCriteriaAsync(gizem, globexs, "Theirs", "Theirs too");
        uint globexVersion = await install.Positions.VersionAsync(gizem, globexs);
        int records = (await install.CriterionRecordsAsync()).Count;

        ApiResult read = await install.Positions.GetAsync(other, acmes);
        (read.Status, read.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"));
        read.Body.ShouldNotContain(Text);
        foreach ((string name, Func<PositionApi, string, Guid, Guid, uint, Task<ApiResult>> send) in EveryChange())
        {
            // Acme's position with its criterion; and Globex's own position with Acme's criterion.
            ApiResult theirs = await send(install.Positions, other, acmes, acmeCriterion, acmeVersion);
            theirs.Status.ShouldBe(email.StartsWith("gani", StringComparison.Ordinal) ? HttpStatusCode.Forbidden : HttpStatusCode.NotFound, name);
            if (name != "add")
            {
                ApiResult crossed = await send(install.Positions, gizem, globexs, acmeCriterion, globexVersion);
                (crossed.Status, crossed.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), $"{name}, Acme's criterion on Globex's position");
            }
        }

        (await install.Positions.CriterionTextsAsync(sena, acmes)).ShouldBe([Text, "Second"]);
        (await install.Positions.VersionAsync(sena, acmes)).ShouldBe(acmeVersion);
        (await install.Positions.CriterionTextsAsync(gizem, globexs)).ShouldBe(["Theirs", "Theirs too"]);
        (await install.Positions.VersionAsync(gizem, globexs)).ShouldBe(globexVersion);
        (await install.CriterionRecordsAsync()).Count.ShouldBe(records);
    }

    [Fact]
    public async Task AC7_a_criterion_sent_with_another_position_of_the_same_organization_is_not_found_and_nothing_changes()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid first = await install.Positions.CreatedAsync(sena);
        Guid second = await install.Positions.CreatedAsync(sena);
        Guid firstsCriterion = (await install.Positions.WithCriteriaAsync(sena, first, Text, "Second"))[0];
        await install.Positions.WithCriteriaAsync(sena, second, "Other", "Other too");
        uint version = await install.Positions.VersionAsync(sena, second);

        foreach ((string name, Func<PositionApi, string, Guid, Guid, uint, Task<ApiResult>> send) in EveryChange().Where(c => c.Name != "add"))
        {
            ApiResult refused = await send(install.Positions, sena, second, firstsCriterion, version);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), name);
        }

        (await install.Positions.CriterionTextsAsync(sena, first)).ShouldBe([Text, "Second"]);
        (await install.Positions.CriterionTextsAsync(sena, second)).ShouldBe(["Other", "Other too"]);
        (await install.Positions.VersionAsync(sena, second)).ShouldBe(version);
    }
}
