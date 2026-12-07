namespace AnewHr.Application.Common.Security;

/// <summary>
/// The one-way hash of an integration key's secret (spec 0023, AC-9). A fast hash suits a 256-bit random secret
/// (Known traps: a fast unsalted hash protects only high-entropy secrets). The only place that compares two hashes,
/// and it does so in constant time (<c>CryptographicOperations.FixedTimeEquals</c>; IntegrationRequestTests pins it).
/// </summary>
public interface IIntegrationKeyHasher
{
    /// <summary>The length of every hash, in bytes.</summary>
    public const int HashBytes = 32;

    byte[] Hash(ReadOnlySpan<byte> secret);

    /// <summary>Hashes <paramref name="secret"/> and compares it with <paramref name="storedHash"/> in constant time.</summary>
    bool Matches(ReadOnlySpan<byte> storedHash, ReadOnlySpan<byte> secret);

    /// <summary>
    /// A hash no secret is known to have, drawn at start-up: compared against when the public identifier is unknown
    /// (or nothing usable was presented), so a failed check takes the same hashing work either way (AC-9).
    /// </summary>
    ReadOnlySpan<byte> DummyHash { get; }
}
