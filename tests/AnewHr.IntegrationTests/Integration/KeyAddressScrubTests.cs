using AnewHr.WebAPI.Security;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>Spec 0023, AC-5 and AC-9 (plan A-9): a query parameter holding the key marker is dropped, every other one kept.</summary>
public sealed class KeyAddressScrubTests
{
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
}
