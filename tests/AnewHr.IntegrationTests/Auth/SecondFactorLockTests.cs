using System.Net;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0004, AC-6: wrong codes count toward spec 0002's lock, on the database.</summary>
[Trait("Category", "Integration")]
public sealed class SecondFactorLockTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string WrongPassword = "not the password at all";
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    private async Task<(AnewHrApiFactory Factory, AuthApi Api)> EnrolledAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _time);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");
        await api.SignInFullyAsync("ada@acme.test", _time);
        _time.Advance(TimeSpan.FromMinutes(1));
        return (factory, api);
    }

    private static async Task WrongCodesAsync(AuthApi api, string pendingToken, int times)
    {
        for (int i = 0; i < times; i++)
        {
            (await api.VerifyCodeAsync(pendingToken, "000000")).Code.ShouldBe("auth.invalid-code");
        }
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_login()
    {
        (AnewHrApiFactory factory, AuthApi api) = await EnrolledAsync();
        await using AnewHrApiFactory _ = factory;
        string pending = (await api.SignInAsync("ada@acme.test")).AccessToken;

        await WrongCodesAsync(api, pending, 5);

        ApiResult locked = await api.VerifyCodeAsync(pending, TotpClock.CodeNow(api.KeyOf("ada@acme.test"), _time));
        locked.Status.ShouldBe(HttpStatusCode.Locked);
        locked.Code.ShouldBe("auth.locked");
        ApiResult password = await api.SignInAsync("ada@acme.test");
        password.Status.ShouldBe(HttpStatusCode.Locked); // the correct password learns nothing either
        password.Code.ShouldBe("auth.locked");
    }

    [Fact]
    public async Task Signing_in_again_does_not_wipe_out_wrong_codes()
    {
        (AnewHrApiFactory factory, AuthApi api) = await EnrolledAsync();
        await using AnewHrApiFactory _ = factory;

        for (int i = 0; i < 5; i++)
        {
            await WrongCodesAsync(api, (await api.SignInAsync("ada@acme.test")).AccessToken, 1);
        }

        (await api.SignInAsync("ada@acme.test")).Code.ShouldBe("auth.locked");
    }

    [Fact]
    public async Task Wrong_passwords_and_codes_mixed_lock_the_login()
    {
        (AnewHrApiFactory factory, AuthApi api) = await EnrolledAsync();
        await using AnewHrApiFactory _ = factory;

        (await api.SignInAsync("ada@acme.test", WrongPassword)).Code.ShouldBe("auth.invalid-credentials");
        (await api.SignInAsync("ada@acme.test", WrongPassword)).Code.ShouldBe("auth.invalid-credentials");
        await WrongCodesAsync(api, (await api.SignInAsync("ada@acme.test")).AccessToken, 2);
        (await api.SignInAsync("ada@acme.test", WrongPassword)).Code.ShouldBe("auth.invalid-credentials");

        (await api.SignInAsync("ada@acme.test")).Code.ShouldBe("auth.locked");
    }

    [Fact]
    public async Task Lock_from_codes_holds_at_14_59_and_ends_at_15_00()
    {
        (AnewHrApiFactory factory, AuthApi api) = await EnrolledAsync();
        await using AnewHrApiFactory _ = factory;
        await WrongCodesAsync(api, (await api.SignInAsync("ada@acme.test")).AccessToken, 5);

        _time.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(59));
        (await api.SignInAsync("ada@acme.test")).Code.ShouldBe("auth.locked");

        _time.Advance(TimeSpan.FromSeconds(1));
        (await api.SignInFullyAsync("ada@acme.test", _time)).Status.ShouldBe(HttpStatusCode.OK);
    }
}
