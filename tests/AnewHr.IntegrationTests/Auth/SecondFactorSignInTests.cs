using System.Net;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0004, AC-1, AC-3, AC-4 and AC-5 against the real host and PostgreSQL.</summary>
[Trait("Category", "Integration")]
public sealed class SecondFactorSignInTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    private async Task<(AnewHrApiFactory Factory, AuthApi Api)> InstalledAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _time);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");
        return (factory, api);
    }

    /// <summary>The operations a pending session must not reach: everything but its own step and sign-out.</summary>
    private static async Task<ApiResult[]> OtherOperationsAsync(AuthApi api, string accessToken) =>
    [
        await api.MeAsync(accessToken),
        await api.UsersAsync(accessToken),
        await api.SecondFactorStatusAsync(accessToken),
        await api.DisableSecondFactorAsync(accessToken, "000000"),
    ];

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.HrManager)]
    public async Task Mandatory_role_without_second_factor_reaches_only_enrolment(Role role)
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Mia Mandatory", "mia@acme.test", role);

        ApiResult signedIn = await api.SignInAsync("mia@acme.test");

        signedIn.Status.ShouldBe(HttpStatusCode.OK);
        signedIn.Json.GetProperty("stage").GetString().ShouldBe("PendingEnrolment");
        signedIn.SessionCookie.ShouldBeNull(); // nothing to continue with a password alone
        foreach (ApiResult refused in await OtherOperationsAsync(api, signedIn.AccessToken))
        {
            refused.Status.ShouldBe(HttpStatusCode.Forbidden);
            refused.Code.ShouldBe("auth.second-factor-required");
        }

        (await api.VerifyCodeAsync(signedIn.AccessToken, "000000")).Code.ShouldBe("auth.second-factor-required"); // not its step
        (await api.StartEnrolmentAsync(signedIn.AccessToken)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Second_factor_sign_in_needs_a_correct_code()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await api.SignInFullyAsync("ada@acme.test", _time); // enrols
        _time.Advance(TimeSpan.FromMinutes(1));

        ApiResult pending = await api.SignInAsync("ada@acme.test");
        pending.Json.GetProperty("stage").GetString().ShouldBe("PendingSecondFactor");
        pending.SessionCookie.ShouldBeNull();

        ApiResult wrong = await api.VerifyCodeAsync(pending.AccessToken, "000000");
        wrong.Status.ShouldBe(HttpStatusCode.Unauthorized);
        wrong.Code.ShouldBe("auth.invalid-code");
        wrong.SessionCookie.ShouldBeNull();

        ApiResult verified = await api.VerifyCodeAsync(pending.AccessToken, TotpClock.CodeNow(api.KeyOf("ada@acme.test"), _time));
        verified.Status.ShouldBe(HttpStatusCode.OK);
        verified.Json.GetProperty("stage").GetString().ShouldBe("Complete");
        verified.SessionCookie.ShouldNotBeNullOrEmpty();
        (await api.MeAsync(verified.AccessToken)).Status.ShouldBe(HttpStatusCode.OK);
        (await api.ContinueAsync(verified.SessionCookie)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Pending_session_refuses_everything_but_code_and_sign_out()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await api.SignInFullyAsync("ada@acme.test", _time);
        ApiResult pending = await api.SignInAsync("ada@acme.test");

        foreach (ApiResult refused in await OtherOperationsAsync(api, pending.AccessToken))
        {
            refused.Status.ShouldBe(HttpStatusCode.Forbidden);
            refused.Code.ShouldBe("auth.second-factor-required");
        }

        (await api.StartEnrolmentAsync(pending.AccessToken)).Code.ShouldBe("auth.second-factor-required"); // it would replace the secret
        (await api.SignOutAsync(pending.AccessToken)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await api.VerifyCodeAsync(pending.AccessToken, "000000")).Code.ShouldBe("auth.session-ended");
    }

    [Fact]
    public async Task Pending_session_ends_after_five_minutes()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await api.SignInFullyAsync("ada@acme.test", _time);
        ApiResult pending = await api.SignInAsync("ada@acme.test");

        _time.Advance(SecondFactorPolicy.PendingLimit);

        (await api.VerifyCodeAsync(pending.AccessToken, TotpClock.CodeNow(api.KeyOf("ada@acme.test"), _time))).Code.ShouldBe("auth.session-ended");
    }

    [Fact]
    public async Task Accepted_code_is_refused_when_used_again()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await api.SignInFullyAsync("ada@acme.test", _time);
        _time.Advance(TimeSpan.FromMinutes(1));
        string code = TotpClock.CodeNow(api.KeyOf("ada@acme.test"), _time);

        (await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, code)).Status.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromSeconds(5)); // still inside the same 30-second window

        ApiResult replay = await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, code);
        replay.Status.ShouldBe(HttpStatusCode.Unauthorized);
        replay.Code.ShouldBe("auth.invalid-code");
    }

    [Fact]
    public async Task Parallel_use_of_one_code_succeeds_once()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await api.SignInFullyAsync("ada@acme.test", _time);
        _time.Advance(TimeSpan.FromMinutes(1));
        string code = TotpClock.CodeNow(api.KeyOf("ada@acme.test"), _time);
        var pending = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            pending.Add((await api.SignInAsync("ada@acme.test")).AccessToken);
        }

        ApiResult[] answers = await Task.WhenAll(pending.Select(token => api.VerifyCodeAsync(token, code)));

        answers.Count(a => a.Status == HttpStatusCode.OK).ShouldBe(1);
        answers.Where(a => a.Status != HttpStatusCode.OK).ShouldAllBe(a => a.Code == "auth.invalid-code");
    }

    [Fact]
    public async Task Code_is_accepted_one_step_either_side_and_refused_two_steps_away()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await api.SignInFullyAsync("ada@acme.test", _time);
        _time.Advance(TimeSpan.FromMinutes(5));
        string key = api.KeyOf("ada@acme.test");
        long now = TotpClock.StepAt(_time.GetUtcNow());

        (await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, TotpClock.CodeAt(key, now - 2))).Code.ShouldBe("auth.invalid-code");
        (await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, TotpClock.CodeAt(key, now + 2))).Code.ShouldBe("auth.invalid-code");
        (await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, TotpClock.CodeAt(key, now - 1))).Status.ShouldBe(HttpStatusCode.OK);
        (await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, TotpClock.CodeAt(key, now))).Status.ShouldBe(HttpStatusCode.OK);
        (await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, TotpClock.CodeAt(key, now + 1))).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Recovery_code_signs_in_once_and_count_drops()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        ApiResult enrolled = await api.SignInFullyAsync("ada@acme.test", _time);
        string recoveryCode = enrolled.Json.GetProperty("recoveryCodes")[3].GetString()!;

        ApiResult recovered = await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, recoveryCode: recoveryCode.ToLowerInvariant());
        recovered.Status.ShouldBe(HttpStatusCode.OK);
        recovered.SessionCookie.ShouldNotBeNullOrEmpty();
        (await api.SecondFactorStatusAsync(recovered.AccessToken)).Json.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(9);

        ApiResult again = await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, recoveryCode: recoveryCode);
        again.Status.ShouldBe(HttpStatusCode.Unauthorized);
        again.Code.ShouldBe("auth.invalid-code");
    }
}
