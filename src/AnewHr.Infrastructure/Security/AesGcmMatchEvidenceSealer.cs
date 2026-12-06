using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// Match evidence at rest (spec 0016, Clarify, Stored as made; S3, S4): AES-256-GCM under a subkey derived from the
/// installation's <c>Auth:SecretKey</c> with HKDF-SHA-256 (info <c>match-evidence</c>), so neither the CV key nor the key
/// of second factors and provider keys is used directly. The authenticated data is organization ‖ assessment ‖ criterion:
/// a value moved to another row, assessment or organization does not open. Stored as <c>k1</c> ‖ nonce ‖ ciphertext ‖ tag,
/// as spec 0015's CV parts (rotation: backlog B-19, B-76).
/// </summary>
public sealed class AesGcmMatchEvidenceSealer : IMatchEvidenceSealer
{
    public const string SubkeyInfo = "match-evidence";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private static readonly byte[] KeyId = "k1"u8.ToArray();

    private readonly byte[] _subkey;

    public AesGcmMatchEvidenceSealer(AuthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _subkey = HKDF.DeriveKey(HashAlgorithmName.SHA256, settings.SecretKey, 32, salt: [], info: Encoding.ASCII.GetBytes(SubkeyInfo));
    }

    public byte[] Seal(ReadOnlySpan<byte> plain, MatchEvidenceBinding binding)
    {
        byte[] sealedValue = new byte[KeyId.Length + NonceBytes + plain.Length + TagBytes];
        KeyId.CopyTo(sealedValue, 0);
        Span<byte> nonce = sealedValue.AsSpan(KeyId.Length, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_subkey, TagBytes);
        aes.Encrypt(nonce, plain, sealedValue.AsSpan(KeyId.Length + NonceBytes, plain.Length), sealedValue.AsSpan(KeyId.Length + NonceBytes + plain.Length), Associated(binding));
        return sealedValue;
    }

    public byte[] Open(ReadOnlySpan<byte> sealedValue, MatchEvidenceBinding binding)
    {
        if (sealedValue.Length < KeyId.Length + NonceBytes + TagBytes || !sealedValue[..KeyId.Length].SequenceEqual(KeyId))
        {
            throw new CryptographicException("The stored value is not sealed match evidence.");
        }

        int length = sealedValue.Length - KeyId.Length - NonceBytes - TagBytes;
        byte[] plain = new byte[length];
        using var aes = new AesGcm(_subkey, TagBytes);
        aes.Decrypt(
            sealedValue.Slice(KeyId.Length, NonceBytes),
            sealedValue.Slice(KeyId.Length + NonceBytes, length),
            sealedValue.Slice(KeyId.Length + NonceBytes + length, TagBytes),
            plain,
            Associated(binding));
        return plain;
    }

    private static byte[] Associated(MatchEvidenceBinding binding)
    {
        byte[] data = new byte[16 * 3];
        binding.TenantId.TryWriteBytes(data.AsSpan(0, 16));
        binding.AssessmentId.TryWriteBytes(data.AsSpan(16, 16));
        binding.CriterionId.TryWriteBytes(data.AsSpan(32, 16));
        return data;
    }
}
