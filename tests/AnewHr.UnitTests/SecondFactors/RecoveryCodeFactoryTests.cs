using System.Security.Cryptography;
using System.Text;
using AnewHr.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>Spec 0004, AC-2, AC-5 and AC-8: distinct readable codes; the stored keyed hash forgives how a code is typed.</summary>
public sealed class RecoveryCodeFactoryTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static RecoveryCodeFactory NewFactory() => new(AuthSettings.From(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            [AuthSettings.SigningKeyKey] = new string('s', AuthSettings.MinimumKeyBytes),
            [AuthSettings.SecretKeyKey] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)),
        })
        .Build()));

    private readonly RecoveryCodeFactory _factory = NewFactory();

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
        string hash = _factory.HashOf(UserId, "0A1B2-C3D4E");

        _factory.HashOf(UserId, "oa1b2 c3d4e").ShouldBe(hash);
        _factory.HashOf(UserId, "0AIB2C3D4E").ShouldBe(hash);
        _factory.HashOf(UserId, "0AlB2-C3D4E").ShouldBe(hash);
    }

    [Fact]
    public void Hash_is_not_the_code() =>
        _factory.HashOf(UserId, "0A1B2-C3D4E").ShouldSatisfyAllConditions(
            h => h.Length.ShouldBe(64),
            h => h.ShouldNotContain("0A1B2", Case.Insensitive));

    [Fact]
    public void Stored_value_cannot_be_reproduced_without_the_key()
    {
        // Review round 1, M-1: 50 bits under a plain SHA-256 fall to a dump alone; the stored value is keyed.
        string plain = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes("0A1B2C3D4E")));
        string withUser = Convert.ToHexStringLower(SHA256.HashData([.. UserId.ToByteArray(), .. Encoding.ASCII.GetBytes("0A1B2C3D4E")]));

        string stored = _factory.HashOf(UserId, "0A1B2-C3D4E");

        stored.ShouldNotBe(plain);
        stored.ShouldNotBe(withUser);
        NewFactory().HashOf(UserId, "0A1B2-C3D4E").ShouldNotBe(stored); // another installation key, another value
    }

    [Fact]
    public void Same_code_of_another_user_is_stored_differently() =>
        _factory.HashOf(Guid.NewGuid(), "0A1B2-C3D4E").ShouldNotBe(_factory.HashOf(UserId, "0A1B2-C3D4E"));

    [Fact]
    public void Different_codes_hash_differently() =>
        _factory.HashOf(UserId, "0A1B2-C3D4E").ShouldNotBe(_factory.HashOf(UserId, "0A1B2-C3D4F"));
}
