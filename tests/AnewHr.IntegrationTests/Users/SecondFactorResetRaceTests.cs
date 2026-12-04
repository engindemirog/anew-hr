using System.Net;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>
/// Spec 0007, AC-2 and AC-4 under concurrency, deterministic: a gated sign-in, or a test transaction
/// holding the rows a parallel request would hold, keeps the reset waiting at the exact point that
/// matters (plan 0007, Risks; docs/conventions.md, Known traps).
/// </summary>
[Trait("Category", "Integration")]
public sealed class SecondFactorResetRaceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeSpan Waits = TimeSpan.FromMilliseconds(750);

    private readonly GatedSessionTokenFactory _tokens = new();

    /// <summary>Ada (Administrator), Bo (Administrator) and Hana (HR Manager), Hana enrolled.</summary>
    private async Task<(AnewHrApiFactory Factory, AuthApi Api, string Ada, string Bo, User BoUser, User Hana)> InstallAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, replaceServices: services =>
        {
            services.RemoveAll<ISessionTokenFactory>();
            services.AddSingleton<ISessionTokenFactory>(_tokens);
        });
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        Guid tenantId = await TestTenants.SetupTenantIdAsync(factory);
        User bo = await TestTenants.AddUserAsync(factory, tenantId, "Bo", "bo@acme.test", Role.Admin);
        User hana = await TestTenants.AddUserAsync(factory, tenantId, "Hana", "hana@acme.test", Role.HrManager);
        string ada = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        string boToken = (await api.SignInFullyAsync("bo@acme.test")).AccessToken;
        await api.SignInFullyAsync("hana@acme.test");
        return (factory, api, ada, boToken, bo, hana);
    }

    private static Task<int> LiveSessionsAsync(AnewHrApiFactory factory, Guid userId) =>
        TestTenants.QueryAsync(factory, c => c.Sessions.IgnoreQueryFilters().CountAsync(s => s.UserId == userId && s.EndedAt == null, Ct));

    private static Task<bool> FactorStoredAsync(AnewHrApiFactory factory, Guid userId) =>
        TestTenants.QueryAsync(factory, c => c.SecondFactors.IgnoreQueryFilters().AnyAsync(f => f.UserId == userId, Ct));

    private static Task<int> ResetRecordsAsync(AnewHrApiFactory factory) =>
        TestTenants.QueryAsync(factory, c => c.UserChangeRecords.IgnoreQueryFilters().CountAsync(r => r.Kind == UserChangeKind.SecondFactorReset, Ct));

    [Fact]
    public async Task A_sign_in_in_flight_during_a_reset_leaves_no_live_session()
    {
        // The production sign-in, held after it read Hana under its shared lock (and saw her second factor
        // on) and before it stores its session: the reset waits for it, then ends the session it stored.
        (AnewHrApiFactory factory, AuthApi api, string ada, string _, User _, User hana) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        int liveBefore = await LiveSessionsAsync(factory, hana.Id);

        _tokens.Arm();
        Task<ApiResult> signIn = api.SignInAsync("hana@acme.test");
        await _tokens.Reached.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Task<ApiResult> reset = api.ResetSecondFactorAsync(ada, hana.Id);
        await Task.WhenAny(reset, Task.Delay(Waits, Ct));
        reset.IsCompleted.ShouldBeFalse("the reset must wait for the sign-in that read the user");

        _tokens.Release();
        ApiResult pending = await signIn.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        pending.Status.ShouldBe(HttpStatusCode.OK);
        (await reset.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.NoContent);

        liveBefore.ShouldBeGreaterThan(0);
        (await LiveSessionsAsync(factory, hana.Id)).ShouldBe(0);
        ApiResult code = await api.VerifyCodeAsync(pending.AccessToken, code: TotpClock.CodeNow(api.KeyOf("hana@acme.test"), TimeProvider.System));
        code.Code.ShouldBe("auth.session-ended");
        (await api.SignInAsync("hana@acme.test")).Json.GetProperty("stage").GetString().ShouldBe("PendingEnrolment");
    }

    [Fact]
    public async Task Two_administrators_resetting_at_once_reset_once()
    {
        (AnewHrApiFactory factory, AuthApi api, string ada, string bo, User _, User hana) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        Task<ApiResult> adas, bos;

        // Both resets start while the organization lock is held, so both are in flight at the same moment.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {hana.TenantId} FOR UPDATE", Ct);

            adas = api.ResetSecondFactorAsync(ada, hana.Id);
            bos = api.ResetSecondFactorAsync(bo, hana.Id);
            await Task.WhenAny(Task.WhenAll(adas, bos), Task.Delay(Waits, Ct));
            (adas.IsCompleted || bos.IsCompleted).ShouldBeFalse("both resets wait for the organization lock");

            await held.CommitAsync(Ct);
        }

        ApiResult[] answers = await Task.WhenAll(adas, bos).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.NoContent, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("second-factor.off");
        (await ResetRecordsAsync(factory)).ShouldBe(1);
    }

    [Fact]
    public async Task A_reset_waits_for_the_organization_lock_and_the_demoted_actor_is_refused()
    {
        // Ada demotes Bo, holding the organization lock as the API does; Bo resets Hana at that moment.
        (AnewHrApiFactory factory, AuthApi api, string _, string bo, User boUser, User hana) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        Task<ApiResult> reset;

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction adasChange = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {hana.TenantId} FOR UPDATE", Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 'Employee' WHERE id = {boUser.Id}", Ct);

            reset = api.ResetSecondFactorAsync(bo, hana.Id);
            await Task.WhenAny(reset, Task.Delay(Waits, Ct));
            reset.IsCompleted.ShouldBeFalse("Bo's reset must wait for the organization lock Ada's change holds");

            await adasChange.CommitAsync(Ct);
        }

        ApiResult answer = await reset.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answer.Status.ShouldBe(HttpStatusCode.Forbidden);
        (await FactorStoredAsync(factory, hana.Id)).ShouldBeTrue();
        (await ResetRecordsAsync(factory)).ShouldBe(0);
    }

    [Fact]
    public async Task A_reset_while_a_code_step_holds_the_second_factor_waits_and_never_deadlocks()
    {
        // A code step updates the second-factor row, then completes its session row. The reset takes the
        // second factor before the user and the sessions, so it waits here and the code step goes on.
        (AnewHrApiFactory factory, AuthApi api, string ada, string _, User _, User hana) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        Task<ApiResult> reset;

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction codeStep = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE second_factors SET last_accepted_step = last_accepted_step + 1 WHERE user_id = {hana.Id}", Ct);

            reset = api.ResetSecondFactorAsync(ada, hana.Id);
            await Task.WhenAny(reset, Task.Delay(Waits, Ct));
            reset.IsCompleted.ShouldBeFalse("the reset must wait for the second-factor row the code step holds");

            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE sessions SET last_used_at = now() WHERE user_id = {hana.Id}", Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM users WHERE id = {hana.Id} FOR SHARE", Ct);
            await codeStep.CommitAsync(Ct);
        }

        (await reset.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await FactorStoredAsync(factory, hana.Id)).ShouldBeFalse();
        (await LiveSessionsAsync(factory, hana.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task A_code_step_in_flight_during_a_reset_counts_one_wrong_code()
    {
        // Review round 1, L-1, the accepted residual (docs/security.md, Administrator reset): a code step that
        // read the second factor before a reset removed it waits for that row, then finds it gone. It answers
        // "wrong code" and counts one failure toward the 15-minute lock; the reset ends its session anyway.
        (AnewHrApiFactory factory, AuthApi api, string _, string _, User _, User hana) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        string pending = (await api.SignInAsync("hana@acme.test")).AccessToken;
        string freshCode = TotpClock.CodeAt(api.KeyOf("hana@acme.test"), TotpClock.StepAt(DateTimeOffset.UtcNow) + 1);
        Task<ApiResult> codeStep;

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction reset = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM second_factors WHERE user_id = {hana.Id}", Ct);

            codeStep = api.VerifyCodeAsync(pending, code: freshCode);
            await Task.WhenAny(codeStep, Task.Delay(Waits, Ct));
            codeStep.IsCompleted.ShouldBeFalse("the code step must wait for the second-factor row the reset holds");

            await reset.CommitAsync(Ct);
        }

        ApiResult answer = await codeStep.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Unauthorized, "auth.invalid-code"));
        SignInThrottle throttle = await TestTenants.QueryAsync(factory, c => c.SignInThrottles.AsNoTracking().SingleAsync(t => t.NormalizedEmail == "HANA@ACME.TEST", Ct));
        throttle.ConsecutiveFailures.ShouldBe(1);
        throttle.LockedUntil.ShouldBeNull();
    }
}
