using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// 10 Crockford base32 characters per code (50 random bits), shown as two groups of five. Stored as
/// SHA-256: the codes are random, not chosen by a person, so a slow hash would add nothing (plan
/// 0004, Risks). Typing is forgiving: case, spaces, dashes, and O/I/L for 0/1 do not matter.
/// </summary>
public sealed class RecoveryCodeFactory : IRecoveryCodeFactory
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int Length = 10;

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

    public string HashOf(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(Normalize(code))));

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
