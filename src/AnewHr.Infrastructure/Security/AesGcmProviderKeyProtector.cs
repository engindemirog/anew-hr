using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// Provider keys at rest (spec 0013, Clarify, The key; S7; ADR-0004): AES-256-GCM under a subkey derived from the
/// installation's <c>Auth:SecretKey</c> with HKDF-SHA-256 (info <c>llm-provider-keys</c>), so the key that protects
/// second-factor secrets is never used for anything else directly. The organization id is the authenticated data: a
/// stored value copied to another organization does not decrypt. Stored as <c>k1.</c> + base64(nonce ‖ ciphertext ‖
/// tag), like the second-factor secrets; the key-id prefix leaves room for rotation (backlog B-76).
/// </summary>
public sealed class AesGcmProviderKeyProtector : IProviderKeyProtector
{
    public const string SubkeyInfo = "llm-provider-keys";
    private const string KeyId = "k1.";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly byte[] _subkey;

    public AesGcmProviderKeyProtector(AuthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _subkey = HKDF.DeriveKey(HashAlgorithmName.SHA256, settings.SecretKey, 32, salt: [], info: Encoding.ASCII.GetBytes(SubkeyInfo));
    }

    public string Protect(ProviderApiKey key, Guid tenantId)
    {
        ArgumentNullException.ThrowIfNull(key);
        byte[] plain = Encoding.UTF8.GetBytes(key.Reveal());
        try
        {
            byte[] sealedBox = new byte[NonceBytes + plain.Length + TagBytes];
            Span<byte> nonce = sealedBox.AsSpan(0, NonceBytes);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(_subkey, TagBytes);
            aes.Encrypt(nonce, plain, sealedBox.AsSpan(NonceBytes, plain.Length), sealedBox.AsSpan(NonceBytes + plain.Length), tenantId.ToByteArray());
            return KeyId + Convert.ToBase64String(sealedBox);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public ProviderApiKey? Unprotect(string protectedKey, Guid tenantId)
    {
        if (string.IsNullOrEmpty(protectedKey) || !protectedKey.StartsWith(KeyId, StringComparison.Ordinal))
        {
            return null;
        }

        byte[] sealedBox;
        try
        {
            sealedBox = Convert.FromBase64String(protectedKey[KeyId.Length..]);
        }
        catch (FormatException)
        {
            return null;
        }

        if (sealedBox.Length <= NonceBytes + TagBytes)
        {
            return null;
        }

        int length = sealedBox.Length - NonceBytes - TagBytes;
        byte[] plain = new byte[length];
        try
        {
            using var aes = new AesGcm(_subkey, TagBytes);
            aes.Decrypt(sealedBox.AsSpan(0, NonceBytes), sealedBox.AsSpan(NonceBytes, length), sealedBox.AsSpan(NonceBytes + length), plain, tenantId.ToByteArray());
            return ProviderApiKey.FromStored(Encoding.UTF8.GetString(plain));
        }
        catch (CryptographicException)
        {
            // Altered, or another organization's: the key counts as rejected and reaches no provider (AC-3).
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }
}
