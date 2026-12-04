using System.Security.Cryptography;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// AES-256-GCM with the installation's <c>Auth:SecretKey</c>, which lives in user-secrets or the
/// environment, never in the database (spec 0004, AC-8). Stored as <c>k1.</c> + base64(nonce ‖
/// ciphertext ‖ tag); the user id is authenticated data, so a row copied to another user fails.
/// The key-id prefix leaves room for a later key rotation (specs/backlog.md).
/// </summary>
public sealed class AesGcmSecretProtector(AuthSettings settings) : ISecretProtector
{
    private const string KeyId = "k1.";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public string Protect(byte[] secret, Guid userId)
    {
        byte[] sealedBox = new byte[NonceBytes + secret.Length + TagBytes];
        Span<byte> nonce = sealedBox.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(settings.SecretKey, TagBytes);
        aes.Encrypt(nonce, secret, sealedBox.AsSpan(NonceBytes, secret.Length), sealedBox.AsSpan(NonceBytes + secret.Length), userId.ToByteArray());
        return KeyId + Convert.ToBase64String(sealedBox);
    }

    public byte[] Unprotect(string protectedSecret, Guid userId)
    {
        if (!protectedSecret.StartsWith(KeyId, StringComparison.Ordinal))
        {
            throw new CryptographicException("Unknown secret key id.");
        }

        byte[] sealedBox = Convert.FromBase64String(protectedSecret[KeyId.Length..]);
        if (sealedBox.Length <= NonceBytes + TagBytes)
        {
            throw new CryptographicException("Stored secret is too short.");
        }

        int length = sealedBox.Length - NonceBytes - TagBytes;
        byte[] secret = new byte[length];
        using var aes = new AesGcm(settings.SecretKey, TagBytes);
        aes.Decrypt(sealedBox.AsSpan(0, NonceBytes), sealedBox.AsSpan(NonceBytes, length), sealedBox.AsSpan(NonceBytes + length), secret, userId.ToByteArray());
        return secret;
    }
}
