namespace AnewHr.Application.Common.Security;

/// <summary>Time-based one-time codes from a standard authenticator app (RFC 6238; spec 0004).</summary>
public interface ITotp
{
    /// <summary>A new random authenticator secret.</summary>
    byte[] CreateSecret();

    /// <summary>The secret as the key a person types into the app (base32).</summary>
    string KeyOf(byte[] secret);

    /// <summary>The <c>otpauth://</c> link the scannable image carries.</summary>
    string LinkOf(byte[] secret, string accountName);

    /// <summary>
    /// The time step the code belongs to, if it is the code of the step at <paramref name="now"/> or
    /// of one step either side; null otherwise. Whether the step was already used is not its concern.
    /// </summary>
    long? MatchStep(byte[] secret, string code, DateTimeOffset now);
}
