using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// Access-token signing and second-factor secret keys. Both come from user-secrets or the
/// environment, never from the repository (docs/security.md, Secrets); the app refuses to start
/// without them.
/// </summary>
public sealed class AuthSettings
{
    public const string SigningKeyKey = "Auth:SigningKey";

    /// <summary>32 random bytes, base64: encrypts the authenticator secrets at rest (spec 0004, AC-8).</summary>
    public const string SecretKeyKey = "Auth:SecretKey";

    public const string Issuer = "anew-hr";
    public const string Audience = "anew-hr";
    public const int MinimumKeyBytes = 32;
    public const int SecretKeyBytes = 32;

    private AuthSettings(SymmetricSecurityKey signingKey, byte[] secretKey)
    {
        SigningKey = signingKey;
        SecretKey = secretKey;
    }

    public SymmetricSecurityKey SigningKey { get; }

    public byte[] SecretKey { get; }

    public static AuthSettings From(IConfiguration configuration)
    {
        string? key = configuration[SigningKeyKey];
        if (string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"{SigningKeyKey} must be set (user-secrets or environment) to at least {MinimumKeyBytes} bytes.");
        }

        return new AuthSettings(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecretKeyFrom(configuration));
    }

    private static byte[] SecretKeyFrom(IConfiguration configuration)
    {
        byte[] secretKey = [];
        string? text = configuration[SecretKeyKey];
        if (!string.IsNullOrEmpty(text))
        {
            try
            {
                secretKey = Convert.FromBase64String(text);
            }
            catch (FormatException)
            {
                secretKey = [];
            }
        }

        if (secretKey.Length != SecretKeyBytes)
        {
            throw new InvalidOperationException(
                $"{SecretKeyKey} must be set (user-secrets or environment) to {SecretKeyBytes} random bytes in base64.");
        }

        return secretKey;
    }
}
