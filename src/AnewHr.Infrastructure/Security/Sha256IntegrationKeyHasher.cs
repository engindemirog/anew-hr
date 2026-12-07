using System.Security.Cryptography;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// SHA-256 of an integration key's 32 random secret bytes (spec 0023, AC-9). Unsalted and fast on purpose: the
/// secret has 256 bits of entropy, nothing to enumerate (Known traps, spec 0004 M-1). Comparison is
/// <see cref="CryptographicOperations.FixedTimeEquals"/> only.
/// </summary>
public sealed class Sha256IntegrationKeyHasher : IIntegrationKeyHasher
{
    private readonly byte[] _dummyHash = RandomNumberGenerator.GetBytes(IIntegrationKeyHasher.HashBytes);

    public ReadOnlySpan<byte> DummyHash => _dummyHash;

    public byte[] Hash(ReadOnlySpan<byte> secret) => SHA256.HashData(secret);

    public bool Matches(ReadOnlySpan<byte> storedHash, ReadOnlySpan<byte> secret)
    {
        Span<byte> computed = stackalloc byte[IIntegrationKeyHasher.HashBytes];
        SHA256.HashData(secret, computed);
        return CryptographicOperations.FixedTimeEquals(computed, storedHash);
    }
}
