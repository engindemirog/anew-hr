namespace AnewHr.Application.Common.Documents;

/// <summary>Which stored part of a CV a sealed value is (spec 0015, AC-8).</summary>
public enum CvPart : byte
{
    Original = 1,
    EvidenceText = 2,
}

/// <summary>What a sealed CV part is bound to: its organization, candidate, CV and part. A value moved elsewhere does not open.</summary>
public readonly record struct CvBinding(Guid TenantId, Guid CandidateId, Guid CvId, CvPart Part);

/// <summary>
/// Encrypts a CV part for storage with a key kept outside the database (spec 0015, Clarify, What is kept; S3, S4): a
/// database copy alone reveals no CV, and a stored value moved to another candidate's row does not open.
/// </summary>
public interface ICvSealer
{
    byte[] Seal(ReadOnlySpan<byte> plain, CvBinding binding);

    /// <summary>The plain bytes; throws <see cref="System.Security.Cryptography.CryptographicException"/> when the value was altered or is bound elsewhere.</summary>
    byte[] Open(ReadOnlySpan<byte> sealedValue, CvBinding binding);
}
