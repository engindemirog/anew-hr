using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>A staff login. The e-mail identifies it across the whole installation (spec 0002).</summary>
public sealed class User : ITenantOwned
{
    public const int FullNameMaxLength = 100;
    public const int EmailMaxLength = 254;

    private User()
    {
        FullName = Email = NormalizedEmail = PasswordHash = string.Empty;
    }

    public User(Guid id, Guid tenantId, string fullName, string email, string passwordHash, Role role, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        FullName = fullName;
        Email = email;
        NormalizedEmail = Normalize(email);
        PasswordHash = passwordHash;
        Role = role;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string FullName { get; private set; }

    public string Email { get; private set; }

    /// <summary>Trimmed, upper-invariant form: sign-in ignores letter case and surrounding spaces.</summary>
    public string NormalizedEmail { get; private set; }

    public string PasswordHash { get; private set; }

    public Role Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static string Normalize(string email) => email.Trim().ToUpperInvariant();
}
