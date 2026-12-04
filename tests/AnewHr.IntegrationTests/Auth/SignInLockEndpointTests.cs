using System.Net;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>
/// Spec 0002, AC-5, against the lock rules PostgreSQL actually runs (review round 2: since fix-1
/// they live in one SQL statement, so the unit tests only exercise the in-memory reference model).
/// </summary>
[Trait("Category", "Integration")]
public sealed class SignInLockEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Wrong = "not the password at all";
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    private async Task<(AnewHrApiFactory Factory, AuthApi Api)> InstalledAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _time);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");
        return (factory, api);
    }

    private static async Task FailAsync(AuthApi api, string email, int times)
    {
        for (int i = 0; i < times; i++)
        {
            (await api.SignInAsync(email, Wrong)).Status.ShouldBe(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task Lock_holds_at_14_59_and_ends_at_15_00_on_the_database()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await FailAsync(api, "ada@acme.test", 5);

        _time.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(59));
        ApiResult stillLocked = await api.SignInAsync("ada@acme.test");
        stillLocked.Status.ShouldBe(HttpStatusCode.Locked);
        stillLocked.Code.ShouldBe("auth.locked");

        _time.Advance(TimeSpan.FromSeconds(1));
        (await api.SignInAsync("ada@acme.test")).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Success_resets_the_count_on_the_database()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;

        // A success is a completed sign-in: for an Admin, through enrolment and then the code (spec 0004).
        await FailAsync(api, "ada@acme.test", 4);
        (await api.SignInFullyAsync("ada@acme.test", _time)).Status.ShouldBe(HttpStatusCode.OK);
        await FailAsync(api, "ada@acme.test", 4); // without the reset these would be failures 5–8 and lock
        (await api.SignInFullyAsync("ada@acme.test", _time)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unknown_email_is_locked_and_released_like_a_login_on_the_database()
    {
        (AnewHrApiFactory factory, AuthApi api) = await InstalledAsync();
        await using AnewHrApiFactory _ = factory;
        await FailAsync(api, "nobody@acme.test", 5);

        _time.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(59));
        ApiResult locked = await api.SignInAsync("nobody@acme.test", Wrong);
        locked.Status.ShouldBe(HttpStatusCode.Locked);
        locked.Code.ShouldBe("auth.locked");

        _time.Advance(TimeSpan.FromSeconds(1));
        ApiResult released = await api.SignInAsync("nobody@acme.test", Wrong);
        released.Status.ShouldBe(HttpStatusCode.Unauthorized);
        released.Code.ShouldBe("auth.invalid-credentials");
    }
}
