using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// Kit suggestions at rest (spec 0018, Clarify, Stored as made; S3, S4; plan amendment A-7): AES-256-GCM under a subkey
/// derived from the installation's <c>Auth:SecretKey</c> with HKDF-SHA-256 (info <c>kit-suggestion</c>), so no other
/// purpose's key is used. The authenticated data is organization ‖ run ‖ suggestion: a value moved to another suggestion,
/// run or organization does not open. Stored as <c>k1</c> ‖ nonce ‖ ciphertext ‖ tag, as spec 0016's match evidence.
/// </summary>
public sealed class AesGcmKitSuggestionSealer : IKitSuggestionSealer
{
    public const string SubkeyInfo = "kit-suggestion";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private static readonly byte[] KeyId = "k1"u8.ToArray();

    private readonly byte[] _subkey;

    public AesGcmKitSuggestionSealer(AuthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _subkey = HKDF.DeriveKey(HashAlgorithmName.SHA256, settings.SecretKey, 32, salt: [], info: Encoding.ASCII.GetBytes(SubkeyInfo));
    }

    public byte[] Seal(ReadOnlySpan<byte> plain, KitSuggestionBinding binding)
    {
        byte[] sealedValue = new byte[KeyId.Length + NonceBytes + plain.Length + TagBytes];
        KeyId.CopyTo(sealedValue, 0);
        Span<byte> nonce = sealedValue.AsSpan(KeyId.Length, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_subkey, TagBytes);
        aes.Encrypt(nonce, plain, sealedValue.AsSpan(KeyId.Length + NonceBytes, plain.Length), sealedValue.AsSpan(KeyId.Length + NonceBytes + plain.Length), Associated(binding));
        return sealedValue;
    }

    public byte[] Open(ReadOnlySpan<byte> sealedValue, KitSuggestionBinding binding)
    {
        if (sealedValue.Length < KeyId.Length + NonceBytes + TagBytes || !sealedValue[..KeyId.Length].SequenceEqual(KeyId))
        {
            throw new CryptographicException("The stored value is not a sealed kit suggestion.");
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

    private static byte[] Associated(KitSuggestionBinding binding)
    {
        byte[] data = new byte[16 * 3];
        binding.TenantId.TryWriteBytes(data.AsSpan(0, 16));
        binding.RunId.TryWriteBytes(data.AsSpan(16, 16));
        binding.SuggestionId.TryWriteBytes(data.AsSpan(32, 16));
        return data;
    }
}
