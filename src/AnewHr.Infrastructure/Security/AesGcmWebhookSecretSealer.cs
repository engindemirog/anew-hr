using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Integrations;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// Webhook signing secrets at rest (spec 0024, Clarify, Signing; AC-1; plan A-4): AES-256-GCM under a subkey derived
/// from the installation's <c>Auth:SecretKey</c> with HKDF-SHA-256 (info <c>webhook-signing-secrets</c>), as provider
/// keys (spec 0013) but with a subkey of its own. The authenticated data is the organization id followed by the
/// endpoint id: a stored value copied to another endpoint or organization does not open. Stored as <c>w1.</c> +
/// base64(nonce ‖ ciphertext ‖ tag); the prefix leaves room for rotation.
/// </summary>
public sealed class AesGcmWebhookSecretSealer : IWebhookSecretSealer
{
    public const string SubkeyInfo = "webhook-signing-secrets";
    private const string KeyId = "w1.";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly byte[] _subkey;

    public AesGcmWebhookSecretSealer(AuthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _subkey = HKDF.DeriveKey(HashAlgorithmName.SHA256, settings.SecretKey, 32, salt: [], info: Encoding.ASCII.GetBytes(SubkeyInfo));
    }

    public string Seal(WebhookSigningSecret secret, Guid tenantId, Guid endpointId)
    {
        ArgumentNullException.ThrowIfNull(secret);
        byte[] plain = Encoding.UTF8.GetBytes(secret.Reveal());
        try
        {
            byte[] sealedBox = new byte[NonceBytes + plain.Length + TagBytes];
            Span<byte> nonce = sealedBox.AsSpan(0, NonceBytes);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(_subkey, TagBytes);
            aes.Encrypt(nonce, plain, sealedBox.AsSpan(NonceBytes, plain.Length), sealedBox.AsSpan(NonceBytes + plain.Length), AssociatedData(tenantId, endpointId));
            return KeyId + Convert.ToBase64String(sealedBox);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public WebhookSigningSecret? Unseal(string sealedSecret, Guid tenantId, Guid endpointId)
    {
        if (string.IsNullOrEmpty(sealedSecret) || !sealedSecret.StartsWith(KeyId, StringComparison.Ordinal))
        {
            return null;
        }

        byte[] sealedBox;
        try
        {
            sealedBox = Convert.FromBase64String(sealedSecret[KeyId.Length..]);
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
            aes.Decrypt(sealedBox.AsSpan(0, NonceBytes), sealedBox.AsSpan(NonceBytes, length), sealedBox.AsSpan(NonceBytes + length), plain, AssociatedData(tenantId, endpointId));
            return WebhookSigningSecret.FromText(Encoding.UTF8.GetString(plain));
        }
        catch (CryptographicException)
        {
            // Altered, or another endpoint's or organization's: nothing is signed with it.
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static byte[] AssociatedData(Guid tenantId, Guid endpointId) => [.. tenantId.ToByteArray(), .. endpointId.ToByteArray()];
}
