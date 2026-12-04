using System.Net;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0004, AC-7: My security switches the second factor on and off for the roles that may.</summary>
[Trait("Category", "Integration")]
public sealed class SecondFactorSettingsTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    private async Task<(AnewHrApiFactory Factory, AuthApi Api)> WithStaffAsync(Role role)
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _time);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");
        await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Sam Staff", "sam@acme.test", role);
        return (factory, api);
    }

    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HiringManager)]
    [InlineData(Role.Employee)]
    public async Task Other_role_switches_second_factor_on_and_off(Role role)
    {
        (AnewHrApiFactory factory, AuthApi api) = await WithStaffAsync(role);
        await using AnewHrApiFactory _ = factory;
        ApiResult signedIn = await api.SignInAsync("sam@acme.test");
        signedIn.Json.GetProperty("stage").GetString().ShouldBe("Complete"); // the password alone, while it is off
        (await api.SecondFactorStatusAsync(signedIn.AccessToken)).Json.GetProperty("enabled").GetBoolean().ShouldBeFalse();

        string key = (await api.StartEnrolmentAsync(signedIn.AccessToken)).Json.GetProperty("key").GetString()!;
        ApiResult confirmed = await api.ConfirmEnrolmentAsync(signedIn.AccessToken, TotpClock.CodeNow(key, _time));
        confirmed.Status.ShouldBe(HttpStatusCode.OK);
        confirmed.Json.GetProperty("recoveryCodes").GetArrayLength().ShouldBe(10);
        ApiResult status = await api.SecondFactorStatusAsync(signedIn.AccessToken);
        status.Json.GetProperty("enabled").GetBoolean().ShouldBeTrue();
        status.Json.GetProperty("mandatory").GetBoolean().ShouldBeFalse();
        (await api.SignInAsync("sam@acme.test")).Json.GetProperty("stage").GetString().ShouldBe("PendingSecondFactor");

        _time.Advance(TimeSpan.FromMinutes(1));
        (await api.DisableSecondFactorAsync(signedIn.AccessToken, "000000")).Code.ShouldBe("auth.invalid-code");
        (await api.DisableSecondFactorAsync(signedIn.AccessToken, TotpClock.CodeNow(key, _time))).Status.ShouldBe(HttpStatusCode.NoContent);

        (await api.SecondFactorStatusAsync(signedIn.AccessToken)).Json.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        ApiResult afterwards = await api.SignInAsync("sam@acme.test");
        afterwards.Json.GetProperty("stage").GetString().ShouldBe("Complete");
        afterwards.SessionCookie.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Confirming_and_restarting_enrolment_in_parallel_never_leave_an_unscanned_secret_on()
    {
        // Review round 1, L-1: a restart read the factor as pending, then saved its new secret over the
        // factor a parallel confirmation had just switched on.
        (AnewHrApiFactory factory, AuthApi api) = await WithStaffAsync(Role.Employee);
        await using AnewHrApiFactory _ = factory;
        string token = (await api.SignInAsync("sam@acme.test")).AccessToken;

        // The restarts start a little later each round (0–30 ms), so on a fast or a slow machine some
        // rounds let the confirmation win and the race after it is checked (review round 2, L-a).
        int confirmedRounds = 0;
        for (int round = 0; round < 40 && confirmedRounds < 3; round++)
        {
            string scanned = (await api.StartEnrolmentAsync(token)).Json.GetProperty("key").GetString()!;
            Task<ApiResult> confirm = api.ConfirmEnrolmentAsync(token, TotpClock.CodeNow(scanned, _time));
            int stagger = round % 7 * 5;
            ApiResult[] restarts = await Task.WhenAll(Enumerable.Range(0, 4).Select(async i =>
            {
                await Task.Delay(stagger + i, TestContext.Current.CancellationToken);
                return await api.StartEnrolmentAsync(token);
            }));
            ApiResult confirmed = await confirm;

            if (confirmed.Status != HttpStatusCode.OK)
            {
                // A restart replaced the key first: refused, nothing switched on (review round 2, L-a).
                confirmed.Code.ShouldBeOneOf("second-factor.already-on", "auth.invalid-code");
                continue;
            }

            confirmedRounds++;
            restarts.Where(r => r.Status != HttpStatusCode.OK).ShouldAllBe(r => r.Code == "second-factor.already-on");
            _time.Advance(TimeSpan.FromMinutes(1));
            ApiResult off = await api.DisableSecondFactorAsync(token, TotpClock.CodeNow(scanned, _time)); // only the scanned key's code works
            off.Status.ShouldBe(HttpStatusCode.NoContent, $"round {round}: the enabled factor no longer holds the scanned secret");
        }

        confirmedRounds.ShouldBeGreaterThan(0, "no round switched the factor on, so the race was never checked");
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.HrManager)]
    public async Task Mandatory_role_cannot_switch_it_off(Role role)
    {
        (AnewHrApiFactory factory, AuthApi api) = await WithStaffAsync(role);
        await using AnewHrApiFactory _ = factory;
        ApiResult signedIn = await api.SignInFullyAsync("sam@acme.test", _time);
        (await api.SecondFactorStatusAsync(signedIn.AccessToken)).Json.GetProperty("mandatory").GetBoolean().ShouldBeTrue();
        _time.Advance(TimeSpan.FromMinutes(1));

        ApiResult refused = await api.DisableSecondFactorAsync(signedIn.AccessToken, TotpClock.CodeNow(api.KeyOf("sam@acme.test"), _time));

        refused.Status.ShouldBe(HttpStatusCode.Conflict);
        refused.Code.ShouldBe("second-factor.mandatory");
        (await api.SecondFactorStatusAsync(signedIn.AccessToken)).Json.GetProperty("enabled").GetBoolean().ShouldBeTrue();
    }
}
