using System.Net;
using System.Text.Json;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Positions;

/// <summary>
/// Spec 0008, AC-7 (the Hiring Manager row rule), AC-8 (Administrators and Employees refused; another
/// organization's position not found for every role and action, nothing changed), S4 and S5.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PositionAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    /// <summary>Every position request, in the shape the web app sends it.</summary>
    private static IEnumerable<(string Name, Func<PositionApi, string, Guid, Task<ApiResult>> Send)> EveryRequest(uint version) =>
    [
        ("list", (api, token, _) => api.ListAsync(token)),
        ("get", (api, token, id) => api.GetAsync(token, id)),
        ("hiring managers", (api, token, _) => api.HiringManagersAsync(token)),
        ("create", (api, token, _) => api.CreateAsync(token)),
        ("edit", (api, token, id) => api.EditAsync(token, id, version)),
        ("open", (api, token, id) => api.ChangeStatusAsync(token, id, "open", version)),
        ("close", (api, token, id) => api.ChangeStatusAsync(token, id, "close", version)),
        ("reopen", (api, token, id) => api.ChangeStatusAsync(token, id, "reopen", version)),
    ];

    private static readonly string[] Writes = ["hiring managers", "create", "edit", "open", "close", "reopen"];

    /// <summary>The answer without its per-request trace id.</summary>
    private static string WithoutTrace(string body) => System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", string.Empty);

    [Fact]
    public async Task AC7_a_hiring_manager_lists_and_reads_only_the_positions_naming_them()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid mineDraft = await install.Positions.CreatedAsync(sena, install.Hilal.Id, title: "Mine, draft");
        Guid mineOpen = await install.Positions.InStatusAsync(sena, PositionStatus.Open, install.Hilal.Id);
        Guid oyas = await install.Positions.CreatedAsync(sena, install.Oya.Id);
        Guid nobodys = await install.Positions.CreatedAsync(sena);

        JsonElement list = (await install.Positions.ListAsync(hilal)).Json.GetProperty("positions");
        list.EnumerateArray().Select(p => p.GetProperty("id").GetGuid()).ShouldBe([mineOpen, mineDraft]);
        ApiResult mine = await install.Positions.GetAsync(hilal, mineDraft);
        mine.Status.ShouldBe(HttpStatusCode.OK);
        mine.Json.GetProperty("title").GetString().ShouldBe("Mine, draft");

        ApiResult unknown = await install.Positions.GetAsync(hilal, Guid.NewGuid());
        foreach (Guid other in new[] { oyas, nobodys })
        {
            ApiResult hidden = await install.Positions.GetAsync(hilal, other);
            (hidden.Status, hidden.Code, WithoutTrace(hidden.Body)).ShouldBe((HttpStatusCode.NotFound, "not-found", WithoutTrace(unknown.Body)), "exactly as an unknown id");
        }
    }

    [Fact]
    public async Task AC7_a_hiring_manager_changes_nothing_not_even_on_their_own_position()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid mine = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        uint version = await install.Positions.VersionAsync(sena, mine);

        foreach ((string name, Func<PositionApi, string, Guid, Task<ApiResult>> send) in EveryRequest(version).Where(r => Writes.Contains(r.Name)))
        {
            ApiResult refused = await send(install.Positions, hilal, mine);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), name);
        }

        (await install.PositionCountAsync()).ShouldBe(1);
        Position stored = await install.StoredAsync(mine);
        (stored.Status, stored.Title).ShouldBe((PositionStatus.Draft, "Backend Developer"));
        (await install.RecordsAsync()).ShouldBe(1);
    }

    [Theory]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task AC8_an_administrator_and_an_employee_are_refused_every_position_request(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string token = await install.TokenAsync(email);
        Guid id = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        uint version = await install.Positions.VersionAsync(sena, id);

        foreach ((string name, Func<PositionApi, string, Guid, Task<ApiResult>> send) in EveryRequest(version))
        {
            ApiResult refused = await send(install.Positions, token, id);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), name);
        }

        (await install.PositionCountAsync()).ShouldBe(1);
        (await install.StoredAsync(id)).Status.ShouldBe(PositionStatus.Draft);
        (await install.RecordsAsync()).ShouldBe(1);
    }

    [Theory]
    [InlineData("gizem@globex.test")]
    [InlineData("gani@globex.test")]
    public async Task AC8_another_organizations_position_is_not_found_for_every_action_and_nothing_changes(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string other = await install.TokenAsync(email);
        Guid acmes = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        uint version = await install.Positions.VersionAsync(sena, acmes);
        bool isHr = email.StartsWith("gizem", StringComparison.Ordinal);

        foreach ((string name, Func<PositionApi, string, Guid, Task<ApiResult>> send) in EveryRequest(version).Where(r => r.Name is "get" or "edit" or "open" or "close" or "reopen"))
        {
            ApiResult answer = await send(install.Positions, other, acmes);
            if (isHr || name == "get")
            {
                (answer.Status, answer.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), name);
            }
            else
            {
                // A Hiring Manager's change is refused by role before any lookup: it reveals nothing either.
                (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), name);
            }
        }

        (await install.Positions.ListAsync(other)).Json.GetProperty("positions").GetArrayLength().ShouldBe(0);
        Position stored = await install.StoredAsync(acmes);
        (stored.Status, stored.Title, stored.TenantId).ShouldBe((PositionStatus.Draft, "Backend Developer", install.AcmeId));
        (await install.RecordsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task AC8_an_organizations_numbers_and_list_are_its_own()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        await install.Positions.CreatedAsync(sena);
        await install.Positions.CreatedAsync(sena);

        ApiResult globex = await install.Positions.CreateAsync(gizem);

        globex.Json.GetProperty("businessId").GetString().ShouldBe($"POZ-{DateTimeOffset.UtcNow.Year}-001");
        (await install.Positions.ListAsync(gizem)).Json.GetProperty("positions").GetArrayLength().ShouldBe(1);
        (await install.Positions.ListAsync(sena)).Json.GetProperty("positions").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task A_hiring_manager_who_leaves_the_role_sees_nothing_and_the_position_keeps_their_name()
    {
        // Spec 0008, Clarify (A hiring manager who leaves the role): the role change ends their sessions (spec 0005).
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync("ada@acme.test");
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.Positions.CreatedAsync(sena, install.Hilal.Id);
        (await install.Auth.ChangeRoleAsync(ada, install.Hilal.Id, "Employee")).Status.ShouldBe(HttpStatusCode.NoContent);

        string asEmployee = await install.TokenAsync("hilal@acme.test");
        (await install.Positions.ListAsync(asEmployee)).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await install.Positions.GetAsync(sena, id)).Json.GetProperty("hiringManager").GetProperty("fullName").GetString().ShouldBe("Hilal Hiring");
        ApiResult kept = await install.Positions.EditAsync(sena, id, await install.Positions.VersionAsync(sena, id), hiringManagerId: install.Hilal.Id);
        (kept.Status, kept.Code).ShouldBe((HttpStatusCode.Conflict, "positions.hiring-manager-invalid"));
        (await install.Positions.EditAsync(sena, id, await install.Positions.VersionAsync(sena, id), hiringManagerId: null)).Status.ShouldBe(HttpStatusCode.OK);
    }
}
