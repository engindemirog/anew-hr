using AnewHr.WebAPI.Security;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>
/// Spec 0023, AC-5 and AC-9 (plan A-9; fix round 1, review L-2 = VERIFY F-1): a query parameter or path segment that
/// holds the key marker or the key's shape — after decoding repeatedly — never reaches a log line; on the integration
/// API only <c>pageSize</c> and <c>after</c> are kept.
/// </summary>
public sealed class KeyAddressScrubTests
{
    /// <summary>A key's shape without the marker: 12 Crockford characters, <c>_</c>, 43 base64url characters.</summary>
    private const string Bare = "ABCDEFGHJKMN_" + Secret;

    private const string Secret = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJ-_01234";

    private const string Key = "anhr_" + Bare;

    [Fact]
    public void The_samples_have_the_key_s_shape()
    {
        Secret.Length.ShouldBe(43);
        Key.Length.ShouldBe(AnewHr.Application.Common.Security.IntegrationKeyText.Length);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("?pageSize=10", "?pageSize=10")]
    [InlineData("?key=anhr_ABC_def", "")]
    [InlineData("?pageSize=10&key=anhr_ABC_def&after=xyz", "?pageSize=10&after=xyz")]
    [InlineData("?KEY=ANHR_abc", "")]
    [InlineData("?anhr_ABC_def", "")]
    [InlineData("?k=%61nhr_ABC_def&pageSize=5", "?pageSize=5")]
    [InlineData("?k=anhr%5FABC&pageSize=5", "?pageSize=5")]
    [InlineData("?k=%ZZanhr%5F", "")]
    public void A9_parameters_holding_the_marker_are_dropped(string query, string expected) =>
        KeyAddressScrub.Scrub(query).ShouldBe(expected);

    [Theory]
    [InlineData("?k=%2561nhr_" + Bare + "&q=1", "?q=1")]
    [InlineData("?k=%252561nhr%255F" + Bare + "&q=1", "?q=1")]
    [InlineData("?k=%25252561nhr_x&q=1", "?q=1")]
    [InlineData("?k=%2525252561nhr_x&q=1", "?q=1")]
    [InlineData("?%2561nhr_x=1&q=1", "?q=1")]
    public void L2_a_marker_encoded_several_times_is_found(string query, string expected) =>
        KeyAddressScrub.Scrub(query).ShouldBe(expected);

    [Theory]
    [InlineData("?token=" + Bare + "&q=1", "?q=1")]
    [InlineData("?token=ABCDEFGHJKMN%5F" + Secret + "&q=1", "?q=1")]
    [InlineData("?token=ABCDEFGHJKMN%255Fabcdefghijklmnopqrstuvwxyz%2541BCDEFGHIJ-_01234&q=1", "?q=1")]
    [InlineData("?token=abcdefghjkmn_" + Secret + "&q=1", "?q=1")]
    [InlineData("?token=Bearer+" + Bare + "&q=1", "?q=1")]
    [InlineData("?" + Bare + "&q=1", "?q=1")]
    public void L2_the_key_shape_without_the_marker_is_dropped(string query, string expected) =>
        KeyAddressScrub.Scrub(query).ShouldBe(expected);

    [Theory]
    [InlineData("?after=x" + Bare + "y")]
    [InlineData("?after=YTEuUE9aLTIwMjYtMDAxLjYzOTAwMDAwMDAwMDAwMDAwMC4wMTkz_WJjZC0xMjM0LTc4OTAtYWJjZC0wMTIzNDU2Nzg5YWI")]
    [InlineData("?after=ABCDEFGHJKMN_short")]
    [InlineData("?pageSize=50&after=cDEuMjAyNi42MA")]
    public void L2_values_that_only_resemble_part_of_a_key_are_kept(string query) =>
        KeyAddressScrub.Scrub(query, integrationPath: true).ShouldBe(query);

    [Theory]
    [InlineData("?pageSize=10&after=abc&tenantId=1&organizationId=2", "?pageSize=10&after=abc")]
    [InlineData("?PAGESIZE=10&After=abc", "?PAGESIZE=10&After=abc")]
    [InlineData("?pageSize=10&pageSize=20", "?pageSize=10&pageSize=20")]
    [InlineData("?key=x&access_token=y&token=z", "")]
    [InlineData("?after=" + Key, "")]
    [InlineData("?after=" + Bare + "&pageSize=3", "?pageSize=3")]
    [InlineData("?pageSize=%2561nhr_x", "")]
    [InlineData("?after", "?after")]
    public void L2_on_the_integration_api_only_page_size_and_after_are_kept(string query, string expected) =>
        KeyAddressScrub.Scrub(query, integrationPath: true).ShouldBe(expected);

    [Fact]
    public void L2_outside_the_integration_api_other_parameters_are_kept() =>
        KeyAddressScrub.Scrub("?tenantId=1&q=Ada", integrationPath: false).ShouldBe("?tenantId=1&q=Ada");

    [Theory]
    [InlineData("/api/integration/v1/positions/" + Key + "/applications", "/api/integration/v1/positions/redacted/applications")]
    [InlineData("/api/integration/v1/positions/" + Bare + "/applications", "/api/integration/v1/positions/redacted/applications")]
    [InlineData("/api/integration/v1/positions/%61nhr_x/applications", "/api/integration/v1/positions/redacted/applications")]
    [InlineData("/api/integration/v1/positions/%2561nhr%255F" + Bare + "/applications", "/api/integration/v1/positions/redacted/applications")]
    [InlineData("/api/v1/positions/" + Key, "/api/v1/positions/redacted")]
    [InlineData("/" + Key, "/redacted")]
    [InlineData("/api/integration/v1/positions/POZ-2026-001/applications", "/api/integration/v1/positions/POZ-2026-001/applications")]
    [InlineData("/api/v1/positions/0193abcd-1234-7890-abcd-0123456789ab", "/api/v1/positions/0193abcd-1234-7890-abcd-0123456789ab")]
    [InlineData("/", "/")]
    [InlineData("", "")]
    public void L2_path_segments_holding_a_key_are_redacted(string path, string expected) =>
        KeyAddressScrub.ScrubPath(path).ShouldBe(expected);
}
