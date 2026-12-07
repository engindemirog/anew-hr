using System.Net;
using System.Text.Json;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>Spec 0023, AC-5, AC-6 and AC-8: one uniform 401, permissions, the key's organization only, keys and staff tokens kept apart, the limit.</summary>
[Trait("Category", "Integration")]
public sealed class IntegrationApiAccessTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    /// <summary>The key with its secret part replaced by another key's: a known public id, a wrong secret.</summary>
    private static string WithOtherSecret(string key) =>
        key[..(IntegrationKeyText.Marker.Length + IntegrationKeyText.PublicIdLength + 1)] + IntegrationKeyText.Generate().Reveal()[^IntegrationKeyText.SecretLength..];

    private static string Shape(RawAnswer answer) =>
        $"{(int)answer.Status}\n{string.Join('\n', answer.Headers.OrderBy(h => h.Key, StringComparer.Ordinal).Select(h => $"{h.Key}: {h.Value}"))}\n{answer.Body}";

    [Fact]
    public async Task AC5_seven_key_failures_get_one_byte_identical_401_naming_only_the_scheme_and_none_is_recorded()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string active) = await install.KeyAsync("Active");
        (Guid revokedId, string revoked) = await install.KeyAsync("Revoked");
        (await install.RevokeAsync(await install.TokenAsync(), revokedId)).Status.ShouldBe(HttpStatusCode.OK);
        string expired = await IntegrationKeySeed.SeedAsync(install.Factory, install.AcmeId, install.Clock.GetUtcNow().AddDays(-31), days: 30);
        (await install.KeyCallAsync("positions", active)).Status.ShouldBe(HttpStatusCode.OK, "the active key is answered");
        int records = (await install.CallRecordsAsync()).Count;

        (string Case, RawAnswer Answer)[] answers =
        [
            ("no authorization header", await install.CallAsync("positions", null)),
            ("a malformed key", await install.CallAsync("positions", "Bearer anhr_not-a-key")),
            ("an unknown public id", await install.KeyCallAsync("positions", IntegrationKeyText.Generate().Reveal())),
            ("a known public id with a wrong secret", await install.KeyCallAsync("positions", WithOtherSecret(active))),
            ("a revoked key", await install.KeyCallAsync("positions", revoked)),
            ("an expired key", await install.KeyCallAsync("positions", expired)),
            ("an active key in the query string only", await install.CallAsync($"positions?key={active}&access_token={active}", null)),
        ];

        foreach ((string name, RawAnswer answer) in answers)
        {
            answer.Status.ShouldBe(HttpStatusCode.Unauthorized, name);
            answer.Header("WWW-Authenticate").ShouldBe("Bearer", name);
            answer.Header("Cache-Control").ShouldBe("no-store", name);
            answer.Json.GetProperty("code").GetString().ShouldBe(AnewHr.Application.Common.Errors.AuthenticationFailedException.IntegrationKeyInvalid, name);
            answer.Body.ShouldNotContain("traceId", customMessage: name);
            answer.Body.ShouldNotContain("items", customMessage: name);
            Shape(answer).ShouldBe(Shape(answers[0].Answer), $"{name}: status, headers and body identical");
        }

        (await install.CallRecordsAsync()).Count.ShouldBe(records);
    }

    [Fact]
    public async Task AC5_a_key_lacking_the_call_s_permission_gets_403_with_no_data_and_is_not_recorded()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string positionsOnly) = await install.KeyAsync("Positions only", ["ReadPositions"]);
        (_, string applicationsOnly) = await install.KeyAsync("Applications only", ["ReadApplications"]);
        Position open = install.NewPosition(PositionStatus.Open);
        await install.SeedAsync(open);

        RawAnswer[] refused =
        [
            await install.KeyCallAsync($"positions/{open.BusinessId}/applications", positionsOnly),
            await install.KeyCallAsync("positions", applicationsOnly),
        ];
        refused.ShouldAllBe(a => a.Status == HttpStatusCode.Forbidden && !a.Body.Contains("items") && !a.Body.Contains(open.BusinessId));
        (await install.KeyCallAsync("positions", positionsOnly)).Status.ShouldBe(HttpStatusCode.OK);
        (await install.KeyCallAsync($"positions/{open.BusinessId}/applications", applicationsOnly)).Status.ShouldBe(HttpStatusCode.OK);
        (await install.CallRecordsAsync()).Count.ShouldBe(2, "the two answered calls only");
    }

    [Fact]
    public async Task L4_invalid_page_input_never_comes_before_the_key_or_the_permission()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string applicationsOnly) = await install.KeyAsync("Applications only", ["ReadApplications"]);
        (_, string positionsOnly) = await install.KeyAsync("Positions only", ["ReadPositions"]);
        Position open = install.NewPosition(PositionStatus.Open);
        await install.SeedAsync(open);
        const string Bad = "pageSize=ten&after=junk";
        RawAnswer uniform = await install.CallAsync("positions", null);

        RawAnswer[] unauthenticated =
        [
            await install.CallAsync($"positions?{Bad}", null),
            await install.CallAsync($"positions/{open.BusinessId}/applications?{Bad}", null),
            await install.KeyCallAsync($"positions?{Bad}", IntegrationKeyText.Generate().Reveal()),
        ];
        foreach (RawAnswer answer in unauthenticated)
        {
            Shape(answer).ShouldBe(Shape(uniform), "invalid page input without a valid key is the uniform 401");
        }

        RawAnswer[] forbidden =
        [
            await install.KeyCallAsync($"positions?{Bad}", applicationsOnly),
            await install.KeyCallAsync($"positions/{open.BusinessId}/applications?{Bad}", positionsOnly),
        ];
        foreach (RawAnswer answer in forbidden)
        {
            answer.Status.ShouldBe(HttpStatusCode.Forbidden, answer.Body);
            answer.Json.GetProperty("code").GetString().ShouldBe("auth.forbidden");
            answer.Body.ShouldNotContain("items");
        }

        (await install.KeyCallAsync($"positions?{Bad}", positionsOnly)).Status.ShouldBe(HttpStatusCode.BadRequest, "with the key and the permission, the input is judged");
        (await install.CallRecordsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_the_organization_is_the_key_s_and_tenant_like_headers_or_parameters_change_nothing()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string acmeKey) = await install.KeyAsync();
        string globexKey = await IntegrationKeySeed.SeedAsync(install.Factory, install.Globex.Id, install.Clock.GetUtcNow());
        Position acme = install.NewPosition(PositionStatus.Open, title: "Acme only");
        Position globex = install.NewPosition(PositionStatus.Open, install.Globex.Id, title: "Globex only", year: 2025);
        await install.SeedAsync(acme, globex);
        string acmeId = install.AcmeId.ToString();
        var tenantLike = new Dictionary<string, string> { ["X-Tenant-Id"] = acmeId, ["X-Organization-Id"] = acmeId, ["Tenant"] = acmeId };

        RawAnswer plain = await install.KeyCallAsync("positions", globexKey);
        RawAnswer dressed = await install.KeyCallAsync($"positions?tenantId={acmeId}&organizationId={acmeId}&tenant={acmeId}", globexKey, tenantLike);
        foreach (RawAnswer answer in new[] { plain, dressed })
        {
            answer.Status.ShouldBe(HttpStatusCode.OK, answer.Body);
            answer.Json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("businessId").GetString()).ShouldBe([globex.BusinessId]);
        }

        plain.Body.ShouldBe(dressed.Body);
        RawAnswer acrossPlain = await install.KeyCallAsync($"positions/{acme.BusinessId}/applications", globexKey);
        RawAnswer acrossDressed = await install.KeyCallAsync($"positions/{acme.BusinessId}/applications?tenantId={acmeId}", globexKey, tenantLike);
        RawAnswer unknown = await install.KeyCallAsync("positions/POZ-2026-999/applications", globexKey);
        new[] { acrossPlain, acrossDressed }.ShouldAllBe(a => a.Status == HttpStatusCode.NotFound && a.Body == unknown.Body);
        (await install.KeyCallAsync($"positions/{acme.BusinessId}/applications", acmeKey)).Status.ShouldBe(HttpStatusCode.OK, "its own key reads it");
    }

    [Fact]
    public async Task AC6_a_key_sent_to_staff_requests_is_not_signed_in_and_staff_tokens_of_every_role_are_refused_on_the_api()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string key) = await install.KeyAsync();
        Position open = install.NewPosition(PositionStatus.Open);
        await install.SeedAsync(open);
        RawAnswer noKey = await install.CallAsync("positions", null);

        foreach (string staff in new[] { $"/api/v1/positions/{open.Id}/pipeline", "/api/v1/positions", "/api/v1/users", IntegrationInstall.KeysUrl })
        {
            RawAnswer refused = await install.KeyCallAsync(staff, key);
            refused.Status.ShouldBe(HttpStatusCode.Unauthorized, staff);
            refused.Body.ShouldNotContain(open.BusinessId, customMessage: staff);
            refused.Body.ShouldNotContain("ada@acme.test", customMessage: staff);
        }

        foreach (string email in new[] { "ada@acme.test", "gul@globex.test" }.Concat(IntegrationInstall.OtherRoles))
        {
            string token = await install.TokenAsync(email);
            (await install.Auth.SendAsync(HttpMethod.Get, "/api/v1/positions", accessToken: token)).Status.ShouldNotBe(HttpStatusCode.Unauthorized, $"{email}'s token is a live session");
            RawAnswer refused = await install.CallAsync("positions", $"Bearer {token}");
            Shape(refused).ShouldBe(Shape(noKey), $"{email}: a staff token is no key");
        }

        (await install.CallRecordsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC8_the_61st_call_in_a_minute_gets_429_with_retry_after_unrecorded_while_a_second_key_is_answered()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (_, string busy) = await install.KeyAsync("Busy");
        (_, string other) = await install.KeyAsync("Other");
        for (int i = 0; i < 60; i++)
        {
            (await install.KeyCallAsync("positions", busy)).Status.ShouldBe(HttpStatusCode.OK, $"call {i + 1}");
        }

        install.Clock.Advance(TimeSpan.FromSeconds(20));
        RawAnswer limited = await install.KeyCallAsync("positions", busy);
        limited.Status.ShouldBe(HttpStatusCode.TooManyRequests);
        int.Parse(limited.Header("Retry-After")!, System.Globalization.CultureInfo.InvariantCulture).ShouldBeInRange(1, 60);
        limited.Header("Cache-Control").ShouldBe("no-store");
        limited.Body.ShouldNotContain("items");
        limited.Json.GetProperty("code").GetString().ShouldBe("integration.rate-limited");
        (await install.CallRecordsAsync()).Count.ShouldBe(60, "the refused call is not recorded");

        (await install.KeyCallAsync("positions", other)).Status.ShouldBe(HttpStatusCode.OK, "a second key of the organization");

        install.Clock.Advance(TimeSpan.FromSeconds(int.Parse(limited.Header("Retry-After")!, System.Globalization.CultureInfo.InvariantCulture)));
        (await install.KeyCallAsync("positions", busy)).Status.ShouldBe(HttpStatusCode.OK, "after the wait");
    }
}
