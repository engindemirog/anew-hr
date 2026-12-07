using System.Security.Cryptography;
using AnewHr.Application.Common.Security;
using AnewHr.Infrastructure.Security;
using Shouldly;

namespace AnewHr.UnitTests.IntegrationKeys;

/// <summary>Spec 0023, AC-9: the secret is kept only as a one-way hash, and the check compares hashes.</summary>
public sealed class IntegrationKeyHasherTests
{
    private readonly Sha256IntegrationKeyHasher _hasher = new();

    [Fact]
    public void AC9_the_hash_is_sha256_of_the_secret_bytes()
    {
        IntegrationKeyText key = IntegrationKeyText.Generate();

        byte[] hash = _hasher.Hash(key.Secret);

        hash.Length.ShouldBe(IIntegrationKeyHasher.HashBytes);
        hash.ShouldBe(SHA256.HashData(key.Secret));
        hash.ShouldNotBe(key.Secret.ToArray());
    }

    [Fact]
    public void AC9_the_right_secret_matches_and_any_other_does_not()
    {
        IntegrationKeyText key = IntegrationKeyText.Generate();
        byte[] stored = _hasher.Hash(key.Secret);
        byte[] other = key.Secret.ToArray();
        other[^1] ^= 1;

        _hasher.Matches(stored, key.Secret).ShouldBeTrue();
        _hasher.Matches(stored, other).ShouldBeFalse();
        _hasher.Matches(stored, IntegrationKeyText.Generate().Secret).ShouldBeFalse();
        _hasher.Matches(stored.AsSpan(0, 31), key.Secret).ShouldBeFalse("a shorter stored hash never matches");
    }

    [Fact]
    public void AC9_the_dummy_hash_is_random_per_hasher_and_matches_no_known_secret()
    {
        var another = new Sha256IntegrationKeyHasher();

        _hasher.DummyHash.Length.ShouldBe(IIntegrationKeyHasher.HashBytes);
        _hasher.DummyHash.ToArray().ShouldNotBe(another.DummyHash.ToArray());
        _hasher.Matches(_hasher.DummyHash, new byte[IntegrationKeyText.SecretBytes]).ShouldBeFalse();
        _hasher.Matches(_hasher.DummyHash, IntegrationKeyText.Generate().Secret).ShouldBeFalse();
    }
}
