using System.Net;
using AnewHr.Domain.Engine;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Engine;

/// <summary>Spec 0013, AC-5 (S4, S5): only an Administrator, and only for their own organization.</summary>
[Trait("Category", "Integration")]
public sealed class EngineProviderAccessTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC5_every_other_role_is_refused_every_request_and_nothing_changes()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        uint version = await install.SavedAsync(ada);
        int entries = (await install.EntriesAsync()).Count;

        foreach (string email in new[] { "sena@acme.test", "mert@acme.test", "hilal@acme.test", "emre@acme.test" })
        {
            string token = await install.TokenAsync(email);
            foreach ((string name, Func<string?, Task<ApiResult>> send) in install.Requests(version))
            {
                ApiResult refused = await send(token);
                refused.Status.ShouldBe(HttpStatusCode.Forbidden, $"{email} {name}: {refused.Body}");
                refused.Body.ShouldNotContain("7Qx2");
            }
        }

        foreach ((string name, Func<string?, Task<ApiResult>> send) in install.Requests(version))
        {
            (await send(null)).Status.ShouldBe(HttpStatusCode.Unauthorized, name);
        }

        EngineProviderSetup stored = (await install.SetupsAsync()).ShouldHaveSingleItem();
        (stored.Model, stored.KeyLastFour, stored.LastTestOutcome).ShouldBe(("claude-opus-5-5", "7Qx2", null));
        (await install.EntriesAsync()).Count.ShouldBe(entries);
        install.Provider.Tests.ShouldBe(0);
    }

    [Fact]
    public async Task AC5_another_organization_s_administrator_sees_none_of_it_and_changes_none_of_it()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        uint version = await install.SavedAsync(ada);
        string gul = await install.TokenAsync("gul@globex.test");

        ApiResult theirs = await install.GetAsync(gul);
        theirs.Json.GetProperty("configured").GetBoolean().ShouldBeFalse();
        theirs.Body.ShouldNotContain("7Qx2");
        foreach (ApiResult refused in new[]
        {
            await install.ChangeModelAsync(gul, "claude-sonnet-5-5", version),
            await install.ReplaceKeyAsync(gul, EngineInstall.GlobexKey, version),
            await install.RemoveAsync(gul, version),
        })
        {
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "engine-provider.changed"), refused.Body);
        }

        (await install.TestAsync(gul, version)).Code.ShouldBe("engine-provider.not-configured");

        // Globex sets up its own, beside Acme's: each organization has its own.
        (await install.SaveAsync(gul, EngineInstall.GlobexKey)).Status.ShouldBe(HttpStatusCode.OK);
        List<EngineProviderSetup> setups = await install.SetupsAsync();
        setups.Select(s => (s.TenantId, s.KeyLastFour)).ShouldBe([(install.AcmeId, "7Qx2"), (install.Globex.Id, "4Gg4")], ignoreOrder: true);
        (await install.GetAsync(ada)).Json.GetProperty("setup").GetProperty("keyLastFour").GetString().ShouldBe("7Qx2");
    }
}
