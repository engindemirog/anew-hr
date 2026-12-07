using System.Buffers.Text;
using System.Security.Cryptography;

namespace AnewHr.Application.Common.Security;

/// <summary>
/// An integration key as text (spec 0023, Clarify, What a key is): the product marker <c>anhr_</c>, a 12-character
/// public identifier (Crockford base32, 60 random bits, shown in the key list so a person or a secret scanner can
/// recognise a leaked key), <c>_</c>, and 43 base64url characters holding 32 random bytes (256 bits) — the secret.
/// Anything else is malformed. The product stores the public identifier and a hash of the secret only (AC-1, AC-9).
/// <para>No text form of this type prints the key: <see cref="ToString"/> is <c>[key]</c>, so a log line, an exception
/// or a record built from it never holds the secret. The text exists for the one creating answer
/// (<see cref="Reveal"/>).</para>
/// </summary>
public sealed class IntegrationKeyText
{
    public const string Marker = "anhr_";

    public const int PublicIdLength = 12;

    public const int SecretBytes = 32;

    /// <summary>The secret as base64url without padding: 43 characters for 32 bytes.</summary>
    public const int SecretLength = 43;

    public const int Length = 5 + PublicIdLength + 1 + SecretLength;

    /// <summary>Crockford's base32: digits and upper-case letters without I, L, O and U.</summary>
    public const string PublicIdAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private readonly byte[] _secret;

    private IntegrationKeyText(string publicId, byte[] secret)
    {
        PublicId = publicId;
        _secret = secret;
    }

    /// <summary>Not a secret (60 bits): what the key list shows and the directory looks up.</summary>
    public string PublicId { get; }

    /// <summary>The 32 secret bytes; hashed, never stored or printed.</summary>
    public ReadOnlySpan<byte> Secret => _secret;

    /// <summary>A new key from the cryptographic random generator.</summary>
    public static IntegrationKeyText Generate()
    {
        Span<char> publicId = stackalloc char[PublicIdLength];
        Span<byte> random = stackalloc byte[PublicIdLength];
        RandomNumberGenerator.Fill(random);
        for (int i = 0; i < PublicIdLength; i++)
        {
            publicId[i] = PublicIdAlphabet[random[i] & 31];
        }

        return new IntegrationKeyText(new string(publicId), RandomNumberGenerator.GetBytes(SecretBytes));
    }

    /// <summary>
    /// Reads a presented key exactly as the product issues it: the marker, an upper-case public identifier of the
    /// alphabet, the separator and the canonical base64url secret, nothing before, after or between (no white space).
    /// </summary>
    public static bool TryParse(string? text, out IntegrationKeyText? key)
    {
        key = null;
        if (text is null || text.Length != Length || !text.StartsWith(Marker, StringComparison.Ordinal) || text[Marker.Length + PublicIdLength] != '_')
        {
            return false;
        }

        string publicId = text.Substring(Marker.Length, PublicIdLength);
        if (publicId.AsSpan().ContainsAnyExcept(PublicIdAlphabet))
        {
            return false;
        }

        ReadOnlySpan<char> secretText = text.AsSpan(Marker.Length + PublicIdLength + 1);
        byte[] secret = new byte[SecretBytes];
        if (Base64Url.DecodeFromChars(secretText, secret, out int consumed, out int written) != System.Buffers.OperationStatus.Done
            || consumed != SecretLength
            || written != SecretBytes
            || !secretText.SequenceEqual(Base64Url.EncodeToString(secret)))
        {
            return false;
        }

        key = new IntegrationKeyText(publicId, secret);
        return true;
    }

    /// <summary>The whole key text: only for the answer that creates the key (shown once, AC-1).</summary>
    public string Reveal() => Marker + PublicId + "_" + Base64Url.EncodeToString(_secret);

    public override string ToString() => "[key]";
}
