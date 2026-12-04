namespace AnewHr.Application.Common.Security;

/// <summary>A slow, salted, versioned password hash (docs/security.md). Never stores or logs the password.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string passwordHash, string password);

    /// <summary>Does the work of a verification for an unknown e-mail, so both answers cost the same (spec 0002, Requirement 2).</summary>
    void VerifyAgainstNothing(string password);
}
