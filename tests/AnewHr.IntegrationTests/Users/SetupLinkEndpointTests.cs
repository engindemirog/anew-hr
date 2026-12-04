using System.Net;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>Spec 0005, AC-3 and AC-4 through the API, on a movable clock.</summary>
[Trait("Category", "Integration")]
public sealed class SetupLinkEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private async Task<(AnewHrApiFactory Factory, AuthApi Api, string Admin)> InstallAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _clock);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        return (factory, api, (await api.SignInFullyAsync("ada@acme.test", _clock)).AccessToken);
    }

    private static string TokenOf(ApiResult issued) => issued.Json.GetProperty("token").GetString()!;

    [Fact]
    public async Task A_link_just_under_72_hours_old_works_and_one_72_hours_old_is_no_longer_valid()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        string early = TokenOf(await api.AddUserAsync(admin, "Rita", "rita@acme.test"));
        string late = TokenOf(await api.AddUserAsync(admin, "Tom", "tom@acme.test"));

        _clock.Advance(SetupLink.Lifetime - TimeSpan.FromSeconds(1));
        (await api.SetPasswordAsync(early)).Status.ShouldBe(HttpStatusCode.NoContent);
        _clock.Advance(TimeSpan.FromSeconds(1));
        ApiResult expired = await api.SetPasswordAsync(late);

        expired.Status.ShouldBe(HttpStatusCode.Conflict);
        expired.Code.ShouldBe("setup-link.invalid");
        (await api.SignInAsync("tom@acme.test")).Code.ShouldBe("auth.invalid-credentials");
    }

    [Fact]
    public async Task A_replaced_link_is_no_longer_valid_and_the_newer_one_works()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        ApiResult added = await api.AddUserAsync(admin, "Rita", "rita@acme.test");
        ApiResult newer = await api.IssueSetupLinkAsync(admin, added.Json.GetProperty("userId").GetGuid());

        (await api.SetPasswordAsync(TokenOf(added))).Code.ShouldBe("setup-link.invalid");
        (await api.SetPasswordAsync(TokenOf(newer))).Status.ShouldBe(HttpStatusCode.NoContent);
        (await api.IssueSetupLinkAsync(admin, added.Json.GetProperty("userId").GetGuid())).Code.ShouldBe("users.not-invited");
    }

    [Theory]
    [InlineData(11, 11, "password")]
    [InlineData(129, 129, "password")]
    [InlineData(12, 14, "repeatPassword")]
    public async Task Lengths_outside_12_to_128_and_entries_that_differ_are_refused_and_the_link_still_works(int length, int repeatLength, string field)
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        string token = TokenOf(await api.AddUserAsync(admin, "Rita", "rita@acme.test"));

        ApiResult refused = await api.SetPasswordAsync(token, new string('p', length), new string('p', repeatLength));

        refused.Status.ShouldBe(HttpStatusCode.BadRequest);
        refused.Json.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue();
        (await api.SetPasswordAsync(token, new string('p', 128))).Status.ShouldBe(HttpStatusCode.NoContent);
        (await api.SignInAsync("rita@acme.test", new string('p', 128))).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_unknown_link_is_no_longer_valid()
    {
        (AnewHrApiFactory factory, AuthApi api, _) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;

        (await api.SetPasswordAsync("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")).Code.ShouldBe("setup-link.invalid");
    }
}
