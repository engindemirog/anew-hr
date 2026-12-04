using System.Net;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0004, AC-2: enrolment completes only with a current code from the shown key; the recovery codes appear once.</summary>
[Trait("Category", "Integration")]
public sealed class EnrolmentEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    private async Task<(AnewHrApiFactory Factory, AuthApi Api, string PendingToken)> PendingEnrolmentAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _time);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");
        return (factory, api, (await api.SignInAsync("ada@acme.test")).AccessToken);
    }

    [Fact]
    public async Task Enrolment_completes_only_with_a_current_code()
    {
        (AnewHrApiFactory factory, AuthApi api, string pending) = await PendingEnrolmentAsync();
        await using AnewHrApiFactory _ = factory;

        ApiResult started = await api.StartEnrolmentAsync(pending);
        started.Status.ShouldBe(HttpStatusCode.OK);
        string key = started.Json.GetProperty("key").GetString()!;
        started.Json.GetProperty("link").GetString()!.ShouldContain("secret=" + key);
        started.Json.GetProperty("qrCodeSvg").GetString()!.ShouldStartWith("<svg");
        long step = TotpClock.StepAt(_time.GetUtcNow());

        foreach (string wrong in new[] { "000000", TotpClock.CodeAt(key, step - 2), TotpClock.CodeAt(key, step + 2) })
        {
            ApiResult refused = await api.ConfirmEnrolmentAsync(pending, wrong);
            refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
            refused.Code.ShouldBe("auth.invalid-code");
        }

        (await api.MeAsync(pending)).Code.ShouldBe("auth.second-factor-required"); // still enrolling

        ApiResult confirmed = await api.ConfirmEnrolmentAsync(pending, TotpClock.CodeAt(key, step));
        confirmed.Status.ShouldBe(HttpStatusCode.OK);
        confirmed.SessionCookie.ShouldNotBeNullOrEmpty();
        (await api.MeAsync(confirmed.AccessToken)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Code_from_another_key_does_not_complete_enrolment()
    {
        (AnewHrApiFactory factory, AuthApi api, string pending) = await PendingEnrolmentAsync();
        await using AnewHrApiFactory _ = factory;
        string firstKey = (await api.StartEnrolmentAsync(pending)).Json.GetProperty("key").GetString()!;
        string shownKey = (await api.StartEnrolmentAsync(pending)).Json.GetProperty("key").GetString()!; // started again: a new key

        shownKey.ShouldNotBe(firstKey);
        (await api.ConfirmEnrolmentAsync(pending, TotpClock.CodeNow(firstKey, _time))).Code.ShouldBe("auth.invalid-code");
        (await api.ConfirmEnrolmentAsync(pending, TotpClock.CodeNow(shownKey, _time))).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Recovery_codes_are_shown_once()
    {
        (AnewHrApiFactory factory, AuthApi api, string pending) = await PendingEnrolmentAsync();
        await using AnewHrApiFactory _ = factory;
        string key = (await api.StartEnrolmentAsync(pending)).Json.GetProperty("key").GetString()!;

        ApiResult confirmed = await api.ConfirmEnrolmentAsync(pending, TotpClock.CodeNow(key, _time));
        string[] codes = [.. confirmed.Json.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!)];
        codes.Length.ShouldBe(10);
        codes.Distinct().Count().ShouldBe(10);

        _time.Advance(TimeSpan.FromMinutes(1));
        ApiResult[] later =
        [
            await api.ConfirmEnrolmentAsync(confirmed.AccessToken, TotpClock.CodeNow(key, _time)),
            await api.StartEnrolmentAsync(confirmed.AccessToken),
            await api.SecondFactorStatusAsync(confirmed.AccessToken),
            await api.MeAsync(confirmed.AccessToken),
        ];

        later[0].Code.ShouldBe("second-factor.already-on");
        later[1].Code.ShouldBe("second-factor.already-on");
        later[2].Json.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(10);
        foreach (string code in codes)
        {
            later.ShouldAllBe(r => !r.Body.Contains(code));
        }
    }
}
