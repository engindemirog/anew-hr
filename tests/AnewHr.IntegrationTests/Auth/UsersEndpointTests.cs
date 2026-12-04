using System.Net;
using System.Text.Json;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0002, AC-8: role check and tenant isolation (BR-09) on the user list.</summary>
[Trait("Category", "Integration")]
public sealed class UsersEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Administrator_lists_only_own_tenant_users()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync("Acme", "Ada Admin", "ada@acme.test");
        Guid acme = await TestTenants.SetupTenantIdAsync(factory);
        await TestTenants.AddUserAsync(factory, acme, "Hana Hr", "hana@acme.test", Role.HrManager);
        Tenant globex = await TestTenants.AddTenantAsync(factory, "Globex");
        await TestTenants.AddUserAsync(factory, globex.Id, "Gus Globex", "gus@globex.test", Role.Admin);
        await TestTenants.AddUserAsync(factory, globex.Id, "Gina Globex", "gina@globex.test", Role.Employee);

        ApiResult acmeList = await api.UsersAsync((await api.SignInFullyAsync("ada@acme.test")).AccessToken);
        ApiResult globexList = await api.UsersAsync((await api.SignInFullyAsync("gus@globex.test")).AccessToken);

        acmeList.Status.ShouldBe(HttpStatusCode.OK);
        Emails(acmeList).ShouldBe(["ada@acme.test", "hana@acme.test"], ignoreOrder: true);
        Emails(globexList).ShouldBe(["gina@globex.test", "gus@globex.test"], ignoreOrder: true);
        acmeList.Body.ShouldNotContain("globex", Case.Insensitive);
    }

    [Theory]
    [InlineData(Role.HrManager)]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HiringManager)]
    [InlineData(Role.Employee)]
    public async Task Other_roles_are_refused_user_list(Role role)
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Sam Staff", "sam@acme.test", role);

        ApiResult refused = await api.UsersAsync((await api.SignInFullyAsync("sam@acme.test")).AccessToken); // an HR Manager enrols first (spec 0004)

        refused.Status.ShouldBe(HttpStatusCode.Forbidden);
        refused.Code.ShouldBe("auth.forbidden");
        refused.Body.ShouldNotContain("ada@acme.test");
    }

    [Fact]
    public async Task User_list_without_session_is_refused()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();

        ApiResult refused = await api.UsersAsync(accessToken: null);
        ApiResult forged = await api.UsersAsync("not.a.token");

        refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
        forged.Status.ShouldBe(HttpStatusCode.Unauthorized);
        refused.Body.ShouldNotContain("ada@acme.test");
    }

    private static IEnumerable<string> Emails(ApiResult result) =>
        result.Json.GetProperty("users").EnumerateArray().Select(u => u.GetProperty("email").GetString()!);
}
