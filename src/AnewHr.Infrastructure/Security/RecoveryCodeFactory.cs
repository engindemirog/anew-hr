using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// 10 Crockford base32 characters per code (50 random bits), shown as two groups of five. Stored as
/// HMAC-SHA-256 under a key derived from <c>Auth:SecretKey</c> (HKDF-SHA-256, info
/// "recovery-codes") over user id ‖ normalized code: 50 bits are few enough to enumerate, so a plain
/// hash would give the codes away to anyone holding a database dump (review round 1, M-1). Without
/// the key, which never enters the database, the stored value cannot be reproduced. Typing is
/// forgiving: case, spaces, dashes, and O/I/L for 0/1 do not matter.
/// </summary>
public sealed class RecoveryCodeFactory(AuthSettings settings) : IRecoveryCodeFactory
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int Length = 10;

    private readonly byte[] _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, settings.SecretKey, 32, salt: [], info: "recovery-codes"u8.ToArray());

    public IReadOnlyList<string> Create(int count)
    {
        var codes = new List<string>(count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (codes.Count < count)
        {
            var code = new StringBuilder(Length + 1);
            for (int i = 0; i < Length; i++)
            {
                if (i == Length / 2)
                {
                    code.Append('-');
                }

                code.Append(Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]);
            }

            if (seen.Add(Normalize(code.ToString())))
            {
                codes.Add(code.ToString());
            }
        }

        return codes;
    }

    public string HashOf(Guid userId, string code)
    {
        byte[] message = [.. userId.ToByteArray(), .. Encoding.ASCII.GetBytes(Normalize(code))];
        return Convert.ToHexStringLower(HMACSHA256.HashData(_key, message));
    }

    private static string Normalize(string code)
    {
        var normalized = new StringBuilder(Length);
        foreach (char c in (code ?? string.Empty).ToUpperInvariant())
        {
            char mapped = c switch { 'O' => '0', 'I' or 'L' => '1', _ => c };
            if (Alphabet.Contains(mapped, StringComparison.Ordinal))
            {
                normalized.Append(mapped);
            }
        }

        return normalized.ToString();
    }
}
