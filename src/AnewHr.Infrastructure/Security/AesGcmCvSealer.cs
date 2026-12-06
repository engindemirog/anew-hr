using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Documents;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// CV parts at rest (spec 0015, Clarify, What is kept; S3, S4): AES-256-GCM under a subkey derived from the installation's
/// <c>Auth:SecretKey</c> with HKDF-SHA-256 (info <c>cv-documents</c>), so the key of second factors and provider keys is
/// never used for CVs directly. The authenticated data is organization ‖ candidate ‖ CV ‖ part: a value moved to another
/// candidate's row, another CV or the other part does not open. Stored as <c>k1</c> ‖ nonce ‖ ciphertext ‖ tag; the
/// key-id prefix leaves room for rotation (backlog B-19, B-76).
/// </summary>
public sealed class AesGcmCvSealer : ICvSealer
{
    public const string SubkeyInfo = "cv-documents";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private static readonly byte[] KeyId = "k1"u8.ToArray();

    private readonly byte[] _subkey;

    public AesGcmCvSealer(AuthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _subkey = HKDF.DeriveKey(HashAlgorithmName.SHA256, settings.SecretKey, 32, salt: [], info: Encoding.ASCII.GetBytes(SubkeyInfo));
    }

    public byte[] Seal(ReadOnlySpan<byte> plain, CvBinding binding)
    {
        byte[] sealedValue = new byte[KeyId.Length + NonceBytes + plain.Length + TagBytes];
        KeyId.CopyTo(sealedValue, 0);
        Span<byte> nonce = sealedValue.AsSpan(KeyId.Length, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_subkey, TagBytes);
        aes.Encrypt(nonce, plain, sealedValue.AsSpan(KeyId.Length + NonceBytes, plain.Length), sealedValue.AsSpan(KeyId.Length + NonceBytes + plain.Length), Associated(binding));
        return sealedValue;
    }

    public byte[] Open(ReadOnlySpan<byte> sealedValue, CvBinding binding)
    {
        if (sealedValue.Length < KeyId.Length + NonceBytes + TagBytes || !sealedValue[..KeyId.Length].SequenceEqual(KeyId))
        {
            throw new CryptographicException("The stored value is not a sealed CV part.");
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

    private static byte[] Associated(CvBinding binding)
    {
        byte[] data = new byte[(16 * 3) + 1];
        binding.TenantId.TryWriteBytes(data.AsSpan(0, 16));
        binding.CandidateId.TryWriteBytes(data.AsSpan(16, 16));
        binding.CvId.TryWriteBytes(data.AsSpan(32, 16));
        data[48] = (byte)binding.Part;
        return data;
    }
}
