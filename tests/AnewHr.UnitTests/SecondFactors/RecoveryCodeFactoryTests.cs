using AnewHr.Infrastructure.Security;
using Shouldly;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>Spec 0004, AC-2 and AC-5: distinct readable codes; the stored hash forgives how a code is typed.</summary>
public sealed class RecoveryCodeFactoryTests
{
    private readonly RecoveryCodeFactory _factory = new();

    [Fact]
    public void Ten_distinct_codes_of_two_groups_of_five()
    {
        IReadOnlyList<string> codes = _factory.Create(10);

        codes.Count.ShouldBe(10);
        codes.Distinct().Count().ShouldBe(10);
        codes.ShouldAllBe(c => System.Text.RegularExpressions.Regex.IsMatch(c, "^[0-9A-HJKMNP-TV-Z]{5}-[0-9A-HJKMNP-TV-Z]{5}$"));
    }

    [Fact]
    public void Hash_ignores_case_spaces_dashes_and_lookalike_letters()
    {
        string hash = _factory.HashOf("0A1B2-C3D4E");

        _factory.HashOf("oa1b2 c3d4e").ShouldBe(hash);
        _factory.HashOf("0AIB2C3D4E").ShouldBe(hash);
        _factory.HashOf("0AlB2-C3D4E").ShouldBe(hash);
    }

    [Fact]
    public void Hash_is_not_the_code() =>
        _factory.HashOf("0A1B2-C3D4E").ShouldSatisfyAllConditions(
            h => h.Length.ShouldBe(64),
            h => h.ShouldNotContain("0A1B2", Case.Insensitive));

    [Fact]
    public void Different_codes_hash_differently() =>
        _factory.HashOf("0A1B2-C3D4E").ShouldNotBe(_factory.HashOf("0A1B2-C3D4F"));
}
