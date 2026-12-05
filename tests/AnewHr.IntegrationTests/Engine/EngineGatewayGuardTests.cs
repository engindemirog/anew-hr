using System.Security.Claims;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Shouldly;

namespace AnewHr.IntegrationTests.Engine;

/// <summary>
/// Spec 0014, AC-9 (B-85), review round 1 L-1: the gateway's guard on the real EF Core unit of work of the host, not
/// only on the unit tests' in-memory one. Inside the unit of work's transaction, and with a tracked change not yet
/// saved, a call is refused before it reaches the provider and before it writes an audit entry.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EngineGatewayGuardTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly EngineTask<EngineIsolationTests.ProbeInput, EngineIsolationTests.ProbeAnswer> Probe =
        new(EnginePurpose.ConnectionTest, "Answer in the given shape.", "probe-1");

    private static async Task InScopeAsync(EngineInstall install, Guid userId, Func<IServiceProvider, Task> work)
    {
        using IServiceScope scope = install.Factory.Services.CreateScope();
        var identity = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(JwtAccessTokenIssuer.TenantClaim, install.AcmeId.ToString()),
                new Claim(JwtAccessTokenIssuer.RoleClaim, nameof(Role.Admin)),
            ],
            authenticationType: "test");
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity), RequestServices = scope.ServiceProvider };
        await work(scope.ServiceProvider);
    }

    private static Task<EngineResult<EngineIsolationTests.ProbeAnswer>> RunAsync(IServiceProvider services) =>
        services.GetRequiredService<IEngineGateway>().RunAsync(Probe, new EngineIsolationTests.ProbeInput(PromptText.FromCriterionText("Five years of C#"), 1), EngineInstall.Ct);

    private static async Task<(EngineInstall Install, Guid AdaId, int EntriesBefore)> SetUpAsync(string connectionString)
    {
        EngineInstall install = await EngineInstall.CreateAsync(connectionString);
        string ada = await install.TokenAsync();
        await install.SavedAsync(ada);
        List<(Domain.Audit.AuditLogEntry Entry, Domain.Audit.AuditEngineDetail Detail)> entries = await install.EntriesAsync();
        install.Provider.Answer = """{"label":"ok"}""";
        return (install, entries[0].Entry.ActorUserId, entries.Count);
    }

    [Fact]
    public async Task S0014_AC9_B85_a_call_inside_the_unit_of_work_s_transaction_is_refused_with_no_provider_call_and_no_entry()
    {
        (EngineInstall install, Guid adaId, int before) = await SetUpAsync(postgres.NewInstallation());
        await using EngineInstall _ = install;

        await InScopeAsync(install, adaId, async services =>
        {
            IUnitOfWork unitOfWork = services.GetRequiredService<IUnitOfWork>();
            await unitOfWork.InTransactionAsync(
                async _ =>
                {
                    unitOfWork.HasOpenTransaction.ShouldBeTrue("the real unit of work reports its open transaction");
                    await Should.ThrowAsync<InvalidOperationException>(() => RunAsync(services));
                    return 0;
                },
                EngineInstall.Ct);
        });

        install.Provider.Calls.ShouldBe(0, "no provider call while a transaction is open");
        (await install.EntriesAsync()).Count.ShouldBe(before, "no audit_engine_details row for a refused call");
    }

    [Fact]
    public async Task S0014_AC9_B85_a_call_after_a_tracked_add_not_yet_saved_is_refused_with_no_provider_call_and_no_entry()
    {
        (EngineInstall install, Guid adaId, int before) = await SetUpAsync(postgres.NewInstallation());
        await using EngineInstall _ = install;

        await InScopeAsync(install, adaId, async services =>
        {
            AnewHrDbContext context = services.GetRequiredService<AnewHrDbContext>();
            context.Add(EngineProviderSetup.Create(install.Globex.Id, EngineProvider.Anthropic, EngineModelCatalogue.ClaudeOpus55, "k1.unsaved", "0000", install.Clock.GetUtcNow(), install.GlobexAdmin.Id));
            services.GetRequiredService<IUnitOfWork>().HasPendingChanges.ShouldBeTrue("the real unit of work reports the tracked add");

            await Should.ThrowAsync<InvalidOperationException>(() => RunAsync(services));
        });

        install.Provider.Calls.ShouldBe(0, "no provider call while a change is pending");
        (await install.EntriesAsync()).Count.ShouldBe(before, "the guard writes no entry and never saves the caller's change");
        (await install.SetupsAsync()).Count.ShouldBe(1, "the tracked add was never saved");
    }

    [Fact]
    public async Task S0014_AC9_B85_the_same_call_outside_a_transaction_with_nothing_pending_is_made_and_recorded()
    {
        (EngineInstall install, Guid adaId, int before) = await SetUpAsync(postgres.NewInstallation());
        await using EngineInstall _ = install;

        await InScopeAsync(install, adaId, async services => (await RunAsync(services)).IsAnswered.ShouldBeTrue());

        install.Provider.Calls.ShouldBe(1);
        (await install.EntriesAsync()).Count.ShouldBe(before + 1);
    }
}
