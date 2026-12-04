using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// Access-token signing settings. The key comes from user-secrets or the environment, never from
/// the repository (docs/security.md, Secrets); the app refuses to start without one.
/// </summary>
public sealed class AuthSettings
{
    public const string SigningKeyKey = "Auth:SigningKey";
    public const string Issuer = "anew-hr";
    public const string Audience = "anew-hr";
    public const int MinimumKeyBytes = 32;

    private AuthSettings(SymmetricSecurityKey signingKey)
    {
        SigningKey = signingKey;
    }

    public SymmetricSecurityKey SigningKey { get; }

    public static AuthSettings From(IConfiguration configuration)
    {
        string? key = configuration[SigningKeyKey];
        if (string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"{SigningKeyKey} must be set (user-secrets or environment) to at least {MinimumKeyBytes} bytes.");
        }

        return new AuthSettings(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)));
    }
}
