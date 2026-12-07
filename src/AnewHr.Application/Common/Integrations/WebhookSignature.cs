using System.Security.Cryptography;
using System.Text;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// The signature header's value (spec 0024, Clarify, Signing; AC-4): <c>v1=</c> and the lower-case hex HMAC-SHA256,
/// under the endpoint's secret text, of the timestamp (Unix seconds at sending), a full stop and the body bytes.
/// </summary>
public static class WebhookSignature
{
    public const string Version = "v1=";

    public static string Compute(WebhookSigningSecret secret, long timestamp, ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(secret);
        byte[] prefix = Encoding.ASCII.GetBytes(timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        byte[] signed = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signed, 0);
        body.CopyTo(signed.AsSpan(prefix.Length));
        byte[] key = secret.KeyBytes();
        try
        {
            return Version + Convert.ToHexStringLower(HMACSHA256.HashData(key, signed));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
