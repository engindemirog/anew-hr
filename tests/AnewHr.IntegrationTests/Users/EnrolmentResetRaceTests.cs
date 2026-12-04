using System.Net;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>
/// Spec 0007, review round 1, M-1: an enrolment confirmation switches the second factor on and stores
/// its recovery codes in one transaction, so a reset between the two writes waits for both and then
/// removes both. Before the fix the codes were stored after the reset and stayed valid, orphaned, for
/// the next enrolment. Deterministic: a gated code factory holds the confirmation between its writes.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EnrolmentResetRaceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly GatedRecoveryCodeFactory _codes = new();

    [Fact]
    public async Task A_reset_during_an_enrolment_confirmation_waits_and_leaves_no_working_recovery_code()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, replaceServices: services =>
        {
            services.RemoveAll<IRecoveryCodeFactory>();
            services.AddSingleton<RecoveryCodeFactory>();
            services.AddSingleton<IRecoveryCodeFactory>(sp =>
            {
                _codes.Inner = sp.GetRequiredService<RecoveryCodeFactory>();
                return _codes;
            });
        });
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        User tom = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Tom", "tom@acme.test", Role.Employee);

        // Tom switches the second factor on from My security; his confirmation is held between its writes.
        string session = (await api.SignInAsync("tom@acme.test")).AccessToken;
        string key = (await api.StartEnrolmentAsync(session)).Json.GetProperty("key").GetString()!;
        _codes.Arm();
        Task<ApiResult> confirmation = api.ConfirmEnrolmentAsync(session, TotpClock.CodeNow(key, TimeProvider.System));
        await _codes.Reached.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        Task<ApiResult> reset = api.ResetSecondFactorAsync(admin, tom.Id);
        await Task.WhenAny(reset, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
        reset.IsCompleted.ShouldBeFalse("the reset must wait for the confirmation that switched the factor on");

        _codes.Release();
        ApiResult confirmed = await confirmation.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        confirmed.Status.ShouldBe(HttpStatusCode.OK);
        string[] returned = confirmed.Json.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToArray();
        (await reset.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.NoContent);

        (await TestTenants.QueryAsync(factory, c => c.RecoveryCodes.IgnoreQueryFilters().CountAsync(r => r.UserId == tom.Id, Ct))).ShouldBe(0);
        (await TestTenants.QueryAsync(factory, c => c.SecondFactors.IgnoreQueryFilters().AnyAsync(f => f.UserId == tom.Id, Ct))).ShouldBeFalse();

        // Tom enrols again; no code handed out by the held confirmation signs him in.
        string again = (await api.SignInAsync("tom@acme.test")).AccessToken;
        string newKey = (await api.StartEnrolmentAsync(again)).Json.GetProperty("key").GetString()!;
        (await api.ConfirmEnrolmentAsync(again, TotpClock.CodeNow(newKey, TimeProvider.System))).Status.ShouldBe(HttpStatusCode.OK);
        foreach (string code in returned.Take(3))
        {
            string pending = (await api.SignInAsync("tom@acme.test")).AccessToken;
            (await api.VerifyCodeAsync(pending, recoveryCode: code)).Code.ShouldBe("auth.invalid-code");
        }
    }
}
