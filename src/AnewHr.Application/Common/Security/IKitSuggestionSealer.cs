namespace AnewHr.Application.Common.Security;

/// <summary>What a sealed kit suggestion is bound to: its organization, run and suggestion. A value moved elsewhere does not open.</summary>
public readonly record struct KitSuggestionBinding(Guid TenantId, Guid RunId, Guid SuggestionId);

/// <summary>
/// Encrypts an engine suggestion's words (question and listen-for line, CV-derived) for storage with a key kept outside the
/// database (spec 0018, Clarify, Stored as made; S3, S4; plan amendment A-7): a database copy alone reveals none of them.
/// </summary>
public interface IKitSuggestionSealer
{
    byte[] Seal(ReadOnlySpan<byte> plain, KitSuggestionBinding binding);

    /// <summary>The plain bytes; throws <see cref="System.Security.Cryptography.CryptographicException"/> when the value was altered or is bound elsewhere.</summary>
    byte[] Open(ReadOnlySpan<byte> sealedValue, KitSuggestionBinding binding);
}
