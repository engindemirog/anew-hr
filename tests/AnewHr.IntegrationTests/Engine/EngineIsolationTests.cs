using System.Security.Claims;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Engine;
using AnewHr.Infrastructure.Security;
using AnewHr.IntegrationTests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Shouldly;

namespace AnewHr.IntegrationTests.Engine;

/// <summary>
/// Spec 0013, AC-5 and AC-9 in the real host: the gateway resolved for an organization uses that organization's own
/// set-up and key, never another's; and no test can reach a real provider.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EngineIsolationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly EngineTask<ProbeInput, ProbeAnswer> Probe = new(EnginePurpose.ConnectionTest, "Answer in the given shape.", "probe-1");

    internal static async Task<EngineResult<ProbeAnswer>> RunAsAsync(EngineInstall install, Guid userId, Guid tenantId)
    {
        using IServiceScope scope = install.Factory.Services.CreateScope();
        var identity = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(JwtAccessTokenIssuer.TenantClaim, tenantId.ToString()),
                new Claim(JwtAccessTokenIssuer.RoleClaim, nameof(Role.Admin)),
            ],
            authenticationType: "test");
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity), RequestServices = scope.ServiceProvider };
        return await scope.ServiceProvider.GetRequiredService<IEngineGateway>()
            .RunAsync(Probe, new ProbeInput(PromptText.FromCriterionText("Five years of C#"), 1), EngineInstall.Ct);
    }

    [Fact]
    public async Task AC5_S4_each_organization_s_gateway_uses_its_own_key_and_one_without_a_set_up_is_not_configured()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        await install.SavedAsync(ada);
        Guid adaId = (await install.EntriesAsync())[0].Entry.ActorUserId;
        install.Provider.Answer = """{"label":"ok"}""";

        (await RunAsAsync(install, adaId, install.AcmeId)).Value.ShouldNotBeNull().Label.ShouldBe("ok");
        (await RunAsAsync(install, install.GlobexAdmin.Id, install.Globex.Id)).Unavailable.ShouldBe(EngineUnavailableReason.NotConfigured);
        (await install.SaveAsync(await install.TokenAsync("gul@globex.test"), EngineInstall.GlobexKey)).Status.ShouldBe(System.Net.HttpStatusCode.OK);
        (await RunAsAsync(install, install.GlobexAdmin.Id, install.Globex.Id)).IsAnswered.ShouldBeTrue();

        install.Provider.KeysSeen.ShouldBe(["7Qx2", "4Gg4"]);
        List<(Domain.Audit.AuditLogEntry Entry, Domain.Audit.AuditEngineDetail Detail)> calls =
            [.. (await install.EntriesAsync()).Where(e => e.Entry.Action == Domain.Audit.AuditAction.EngineCalled)];
        calls.Select(c => (c.Entry.TenantId, c.Detail.Outcome)).ShouldBe(
            [(install.AcmeId, EngineOutcome.Succeeded), (install.Globex.Id, EngineOutcome.NotConfigured), (install.Globex.Id, EngineOutcome.Succeeded)]);
    }

    [Fact]
    public async Task AC9_self_test_the_host_s_provider_network_refuses_a_real_call()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation(), realAdapter: true);
        string ada = await install.TokenAsync();
        await install.SavedAsync(ada);
        Guid adaId = (await install.EntriesAsync())[0].Entry.ActorUserId;

        install.Factory.Services.GetServices<IEngineProviderAdapter>().ShouldHaveSingleItem().ShouldBeOfType<AnthropicProviderAdapter>();
        EngineResult<ProbeAnswer> result = await RunAsAsync(install, adaId, install.AcmeId);

        result.Unavailable.ShouldBe(EngineUnavailableReason.Unreachable);
        install.Network.Refused.ShouldBe(1 + AnthropicProviderAdapter.GatewayRetries, "every try was refused before it left the process");
    }

    public sealed record ProbeInput(PromptText Criterion, int Count) : IPromptInput;

    public sealed record ProbeAnswer(string Label);
}
