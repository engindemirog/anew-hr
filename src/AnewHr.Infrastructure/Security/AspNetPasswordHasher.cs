using AnewHr.Application.Common.Security;
using Microsoft.AspNetCore.Identity;

namespace AnewHr.Infrastructure.Security;

/// <summary>
/// ASP.NET Core's PBKDF2-HMAC-SHA512 hasher (salted, 100k iterations, versioned format). nArchitecture's
/// <c>HashingHelper</c> is a single HMAC pass, too fast for passwords (plan 0002, Risks).
/// </summary>
public sealed class AspNetPasswordHasher : IPasswordHasher
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object Subject = new();
    private static readonly Lazy<string> NothingHash = new(() => Hasher.HashPassword(Subject, Guid.NewGuid().ToString("N")));

    public string Hash(string password) => Hasher.HashPassword(Subject, password);

    public bool Verify(string passwordHash, string password) =>
        Hasher.VerifyHashedPassword(Subject, passwordHash, password) is not PasswordVerificationResult.Failed;

    public void VerifyAgainstNothing(string password) => _ = Hasher.VerifyHashedPassword(Subject, NothingHash.Value, password);
}
