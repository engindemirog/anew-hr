using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>32 random bytes per setup link, base64url in the link; only the SHA-256 hash is stored (spec 0005, AC-11).</summary>
public sealed class SetupLinkTokenFactory : ISetupLinkTokenFactory
{
    public SetupLinkToken Create()
    {
        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return new SetupLinkToken(token, HashOf(token));
    }

    public string HashOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
