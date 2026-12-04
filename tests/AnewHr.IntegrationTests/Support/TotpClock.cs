using AnewHr.Infrastructure.Security;

namespace AnewHr.IntegrationTests.Support;

/// <summary>Plays the authenticator app: the code of a typed key at a time step.</summary>
public static class TotpClock
{
    public static long StepAt(DateTimeOffset at) => Rfc6238Totp.StepAt(at);

    public static string CodeAt(string key, long step) => Rfc6238Totp.CodeAt(SecretOf(key), step);

    public static string CodeNow(string key, TimeProvider clock) => CodeAt(key, StepAt(clock.GetUtcNow()));

    /// <summary>The secret bytes of a base32 key, as the app reads them.</summary>
    public static byte[] SecretOf(string key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0;
        int bits = 0;
        foreach (char c in key)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. bytes];
    }
}
