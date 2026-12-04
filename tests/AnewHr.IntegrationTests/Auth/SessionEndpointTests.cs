using System.Net;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0002, AC-6 and AC-7, with a movable clock.</summary>
[Trait("Category", "Integration")]
public sealed class SessionEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    private async Task<(AnewHrApiFactory Factory, AuthApi Api, ApiResult SignedIn)> SignedInAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _time);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        return (factory, api, await api.SignInFullyAsync("ada@acme.test", _time)); // an Admin enrols the second factor (spec 0004)
    }

    [Fact]
    public async Task Session_continues_after_access_expiry()
    {
        (AnewHrApiFactory factory, AuthApi api, ApiResult signedIn) = await SignedInAsync();
        await using AnewHrApiFactory _ = factory;

        _time.Advance(TimeSpan.FromMinutes(16));
        ApiResult expired = await api.MeAsync(signedIn.AccessToken);
        expired.Status.ShouldBe(HttpStatusCode.Unauthorized);
        expired.Code.ShouldBe("auth.session-required");

        ApiResult continued = await api.ContinueAsync(signedIn.SessionCookie);
        continued.Status.ShouldBe(HttpStatusCode.OK);
        continued.SessionCookie.ShouldNotBe(signedIn.SessionCookie);
        (await api.MeAsync(continued.AccessToken)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Session_ends_after_seven_days_unused()
    {
        (AnewHrApiFactory factory, AuthApi api, ApiResult signedIn) = await SignedInAsync();
        await using AnewHrApiFactory _ = factory;

        _time.Advance(TimeSpan.FromDays(6) + TimeSpan.FromHours(23));
        ApiResult stillAlive = await api.ContinueAsync(signedIn.SessionCookie);
        stillAlive.Status.ShouldBe(HttpStatusCode.OK);

        _time.Advance(TimeSpan.FromDays(7));
        ApiResult ended = await api.ContinueAsync(stillAlive.SessionCookie);
        ended.Status.ShouldBe(HttpStatusCode.Unauthorized);
        ended.Code.ShouldBe("auth.session-ended");
    }

    [Fact]
    public async Task Signed_out_session_cannot_continue()
    {
        (AnewHrApiFactory factory, AuthApi api, ApiResult signedIn) = await SignedInAsync();
        await using AnewHrApiFactory _ = factory;
        ApiResult otherDevice = await api.SignInFullyAsync("ada@acme.test", _time);

        (await api.SignOutAsync(signedIn.AccessToken)).Status.ShouldBe(HttpStatusCode.NoContent);

        ApiResult resumed = await api.ContinueAsync(signedIn.SessionCookie);
        resumed.Status.ShouldBe(HttpStatusCode.Unauthorized);
        resumed.Code.ShouldBe("auth.session-ended");
        (await api.ContinueAsync(otherDevice.SessionCookie)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Used_session_token_cannot_be_reused()
    {
        (AnewHrApiFactory factory, AuthApi api, ApiResult signedIn) = await SignedInAsync();
        await using AnewHrApiFactory _ = factory;

        ApiResult continued = await api.ContinueAsync(signedIn.SessionCookie);
        continued.Status.ShouldBe(HttpStatusCode.OK);

        ApiResult replay = await api.ContinueAsync(signedIn.SessionCookie);
        replay.Status.ShouldBe(HttpStatusCode.Unauthorized);
        replay.Code.ShouldBe("auth.session-ended");
        (await api.ContinueAsync(continued.SessionCookie)).Status.ShouldBe(HttpStatusCode.Unauthorized); // the replay ended the session
    }

    [Fact]
    public async Task Parallel_exchanges_of_one_session_token_succeed_once()
    {
        // Review round 1, M-1: both requests used to pass the check and both rotate.
        (AnewHrApiFactory factory, AuthApi api, ApiResult signedIn) = await SignedInAsync();
        await using AnewHrApiFactory _ = factory;

        ApiResult[] answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => api.ContinueAsync(signedIn.SessionCookie)));

        answers.Count(a => a.Status == HttpStatusCode.OK).ShouldBe(1);
        answers.Where(a => a.Status != HttpStatusCode.OK).ShouldAllBe(a => a.Status == HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Access_token_is_refused_after_sign_out()
    {
        // Review round 1, M-3 (AC-7): signing out ends the session for its access token too.
        (AnewHrApiFactory factory, AuthApi api, ApiResult signedIn) = await SignedInAsync();
        await using AnewHrApiFactory _ = factory;

        (await api.SignOutAsync(signedIn.AccessToken)).Status.ShouldBe(HttpStatusCode.NoContent);

        foreach (ApiResult refused in new[] { await api.MeAsync(signedIn.AccessToken), await api.UsersAsync(signedIn.AccessToken) })
        {
            refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
            refused.Code.ShouldBe("auth.session-ended");
        }
    }
}
