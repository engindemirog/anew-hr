using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// RFC 6238 time-based codes: HMAC-SHA-1, 6 digits, 30-second steps — what every common
/// authenticator app uses. Written here rather than taken from Otp.NET, whose last release is older
/// than the 12-month rule of docs/security.md (plan 0004, Amendment A-1); the RFC's own test vectors
/// prove it (TotpTests).
/// </summary>
public sealed class Rfc6238Totp : ITotp
{
    public const string Issuer = "ANEW HR";
    private const int SecretBytes = 20; // 160 bits, the RFC 4226 recommendation for SHA-1
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public byte[] CreateSecret() => RandomNumberGenerator.GetBytes(SecretBytes);

    public string KeyOf(byte[] secret) => Base32(secret);

    public string LinkOf(byte[] secret, string accountName)
    {
        string label = Uri.EscapeDataString($"{Issuer}:{accountName}");
        return $"otpauth://totp/{label}?secret={Base32(secret)}&issuer={Uri.EscapeDataString(Issuer)}"
            + $"&algorithm=SHA1&digits={SecondFactorPolicy.CodeDigits}&period={(int)SecondFactorPolicy.Step.TotalSeconds}";
    }

    public long? MatchStep(byte[] secret, string code, DateTimeOffset now)
    {
        string typed = (code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (typed.Length != SecondFactorPolicy.CodeDigits || !typed.All(char.IsAsciiDigit))
        {
            return null;
        }

        long current = StepAt(now);
        long? matched = null;
        byte[] presented = Encoding.ASCII.GetBytes(typed);
        for (long step = current - SecondFactorPolicy.AcceptedDriftSteps; step <= current + SecondFactorPolicy.AcceptedDriftSteps; step++)
        {
            // Every candidate is compared, in constant time, so timing reveals nothing about which matched.
            if (CryptographicOperations.FixedTimeEquals(presented, Encoding.ASCII.GetBytes(CodeAt(secret, step))))
            {
                matched ??= step;
            }
        }

        return matched;
    }

    public static long StepAt(DateTimeOffset at) => at.ToUnixTimeSeconds() / (long)SecondFactorPolicy.Step.TotalSeconds;

    /// <summary>The code of a time step (RFC 4226 HOTP with the step as counter).</summary>
    public static string CodeAt(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(secret, counter, hash);
        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        int modulus = (int)Math.Pow(10, SecondFactorPolicy.CodeDigits);
        return (binary % modulus).ToString(CultureInfo.InvariantCulture).PadLeft(SecondFactorPolicy.CodeDigits, '0');
    }

    private static string Base32(byte[] data)
    {
        var text = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0;
        int bits = 0;
        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                text.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            text.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return text.ToString();
    }
}
