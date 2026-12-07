using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// A webhook endpoint's signing secret (spec 0024, Clarify, Signing; AC-1): the product marker <c>anhr_whsec_</c> and 43
/// base64url characters holding 32 random bytes (256 bits). The receiver signs with the whole text as the HMAC key. It
/// is shown once, kept only sealed (<see cref="IWebhookSecretSealer"/>), and no text form prints it:
/// <see cref="ToString"/> is <c>[secret]</c>.
/// </summary>
public sealed class WebhookSigningSecret
{
    public const string Marker = "anhr_whsec_";

    public const int SecretBytes = 32;

    public const int Length = 11 + 43;

    private readonly string _text;

    private WebhookSigningSecret(string text) => _text = text;

    /// <summary>A new secret from the cryptographic random generator.</summary>
    public static WebhookSigningSecret Generate() => new(Marker + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SecretBytes)));

    /// <summary>Reads a secret exactly as the product issues it (after unsealing); anything else is none.</summary>
    public static WebhookSigningSecret? FromText(string? text)
    {
        if (text is null || text.Length != Length || !text.StartsWith(Marker, StringComparison.Ordinal))
        {
            return null;
        }

        ReadOnlySpan<char> body = text.AsSpan(Marker.Length);
        byte[] bytes = new byte[SecretBytes];
        return Base64Url.DecodeFromChars(body, bytes, out int consumed, out int written) == System.Buffers.OperationStatus.Done
            && consumed == body.Length && written == SecretBytes && body.SequenceEqual(Base64Url.EncodeToString(bytes))
            ? new WebhookSigningSecret(text)
            : null;
    }

    /// <summary>The HMAC key: the secret's whole text as UTF-8, as the receiver holds it.</summary>
    internal byte[] KeyBytes() => Encoding.UTF8.GetBytes(_text);

    /// <summary>The whole secret: only for the registering answer (shown once) and the sealer.</summary>
    public string Reveal() => _text;

    public override string ToString() => "[secret]";
}
