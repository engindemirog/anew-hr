namespace AnewHr.Application.Common.Security;

/// <summary>What sealed match evidence is bound to: its organization, assessment and criterion. A value moved elsewhere does not open.</summary>
public readonly record struct MatchEvidenceBinding(Guid TenantId, Guid AssessmentId, Guid CriterionId);

/// <summary>
/// Encrypts a row's CV-derived words (explanation and passages) for storage with a key kept outside the database (spec
/// 0016, Clarify, Stored as made; S3, S4): a database copy alone reveals none of them.
/// </summary>
public interface IMatchEvidenceSealer
{
    byte[] Seal(ReadOnlySpan<byte> plain, MatchEvidenceBinding binding);

    /// <summary>The plain bytes; throws <see cref="System.Security.Cryptography.CryptographicException"/> when the value was altered or is bound elsewhere.</summary>
    byte[] Open(ReadOnlySpan<byte> sealedValue, MatchEvidenceBinding binding);
}
