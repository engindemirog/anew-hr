namespace AnewHr.Application.Common.Security;

/// <summary>
/// Encrypts an authenticator secret for storage with a key kept outside the database, so a database
/// dump alone reveals no secret (spec 0004, AC-8). The ciphertext is bound to its user.
/// </summary>
public interface ISecretProtector
{
    string Protect(byte[] secret, Guid userId);

    /// <summary>The secret; throws if the stored value was altered or belongs to another user.</summary>
    byte[] Unprotect(string protectedSecret, Guid userId);
}
