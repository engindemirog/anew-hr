using System.Net;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0002, AC-1, AC-2, AC-3 against a real database.</summary>
[Trait("Category", "Integration")]
public sealed class SetupEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Setup_on_fresh_installation_creates_tenant_and_administrator()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());

        (await api.SendAsync(HttpMethod.Get, "/api/v1/setup")).Json.GetProperty("setupRequired").GetBoolean().ShouldBeTrue();
        (await api.SetupAsync("Acme", "Ada Admin", "ada@acme.test")).Status.ShouldBe(HttpStatusCode.NoContent);

        ApiResult signedIn = await api.SignInFullyAsync("ada@acme.test"); // through enrolment (spec 0004)
        signedIn.Status.ShouldBe(HttpStatusCode.OK);
        ApiResult me = await api.MeAsync(signedIn.AccessToken);
        me.Status.ShouldBe(HttpStatusCode.OK);
        me.Json.GetProperty("fullName").GetString().ShouldBe("Ada Admin");
        me.Json.GetProperty("organizationName").GetString().ShouldBe("Acme");
        me.Json.GetProperty("role").GetString().ShouldBe("Admin");
    }

    [Fact]
    public async Task Setup_is_refused_once_a_tenant_exists()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();

        ApiResult second = await api.SetupAsync("Other", "Bob", "bob@other.test");

        second.Status.ShouldBe(HttpStatusCode.Conflict);
        second.Code.ShouldBe("setup.already-done");
        (await api.SendAsync(HttpMethod.Get, "/api/v1/setup")).Json.GetProperty("setupRequired").GetBoolean().ShouldBeFalse();
        (await TestTenants.QueryAsync(factory, c => c.Tenants.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_setups_create_exactly_one_tenant()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        HttpClient client = factory.CreateApiClient();

        ApiResult[] results = await Task.WhenAll(Enumerable.Range(0, 2).Select(i =>
            new AuthApi(client).SetupAsync($"Org {i}", $"Person {i}", $"person{i}@org.test")));

        results.Count(r => r.Status == HttpStatusCode.NoContent).ShouldBe(1);
        results.Count(r => r.Status == HttpStatusCode.Conflict).ShouldBe(1);
        (await TestTenants.QueryAsync(factory, c => c.Tenants.CountAsync(Ct))).ShouldBe(1);
        (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Database_lock_alone_lets_only_one_first_tenant_be_saved()
    {
        // Review round 1, I-2: two setups that both passed the "no tenant yet" check still collide on
        // the installation lock in the database; the pre-check is not what keeps the installation single.
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        using IServiceScope first = factory.Services.CreateScope();
        using IServiceScope second = factory.Services.CreateScope();

        Task Claim(IServiceScope scope, string name)
        {
            scope.ServiceProvider.GetRequiredService<ITenantRepository>()
                .AddFirstTenant(new Tenant(Guid.CreateVersion7(), name, DateTimeOffset.UtcNow));
            return scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        }

        Task[] saves = [Claim(first, "Org A"), Claim(second, "Org B")];
        await Should.ThrowAsync<ConflictException>(async () => await Task.WhenAll(saves));

        saves.Count(t => t.IsCompletedSuccessfully).ShouldBe(1);
        (await TestTenants.QueryAsync(factory, c => c.Tenants.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Refused_setup_creates_nothing()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());

        ApiResult refused = await api.SetupAsync(" ", "Ada", "not-an-email", new string('p', 11));

        refused.Status.ShouldBe(HttpStatusCode.BadRequest);
        refused.Code.ShouldBe("validation");
        var errors = refused.Json.GetProperty("errors");
        errors.GetProperty("organizationName")[0].GetString().ShouldBe("validation.required");
        errors.GetProperty("email")[0].GetString().ShouldBe("validation.email");
        errors.GetProperty("password")[0].GetString().ShouldBe("validation.password-length");
        errors.TryGetProperty("fullName", out _).ShouldBeFalse();
        (await TestTenants.QueryAsync(factory, c => c.Tenants.CountAsync(Ct))).ShouldBe(0);
        (await api.SendAsync(HttpMethod.Get, "/api/v1/setup")).Json.GetProperty("setupRequired").GetBoolean().ShouldBeTrue();
    }
}
