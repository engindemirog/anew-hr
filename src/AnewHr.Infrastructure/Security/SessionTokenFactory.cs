using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>32 random bytes per token; only the SHA-256 hash is stored, so a database leak yields no usable token.</summary>
public sealed class SessionTokenFactory : ISessionTokenFactory
{
    public SessionToken Create()
    {
        string token = Base64Url(RandomNumberGenerator.GetBytes(32));
        return new SessionToken(token, HashOf(token));
    }

    public string HashOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
