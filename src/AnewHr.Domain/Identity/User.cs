using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>
/// A staff login. The e-mail identifies it across the whole installation (spec 0002). An Administrator
/// adds it as <see cref="UserStatus.Invited"/>; it becomes <see cref="UserStatus.Active"/> once the
/// person sets their own password (spec 0005).
/// </summary>
public sealed class User : ITenantOwned
{
    public const int FullNameMaxLength = 100;
    public const int EmailMaxLength = 254;

    private User()
    {
        FullName = Email = NormalizedEmail = string.Empty;
    }

    /// <summary>An active login with a password: the Administrator created at setup (spec 0002).</summary>
    public User(Guid id, Guid tenantId, string fullName, string email, string passwordHash, Role role, DateTimeOffset createdAt)
        : this(id, tenantId, fullName, email, role, createdAt)
    {
        PasswordHash = passwordHash;
        Status = UserStatus.Active;
    }

    private User(Guid id, Guid tenantId, string fullName, string email, Role role, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        FullName = fullName.Trim();
        Email = email.Trim();
        NormalizedEmail = Normalize(email);
        Role = role;
        CreatedAt = createdAt;
        Status = UserStatus.Invited;
    }

    /// <summary>A colleague added by an Administrator: no password until they set one (spec 0005, Requirement 1).</summary>
    public static User Invite(Guid id, Guid tenantId, string fullName, string email, Role role, DateTimeOffset createdAt) =>
        new(id, tenantId, fullName, email, role, createdAt);

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string FullName { get; private set; }

    public string Email { get; private set; }

    /// <summary>Trimmed, upper-invariant form: sign-in ignores letter case and surrounding spaces.</summary>
    public string NormalizedEmail { get; private set; }

    /// <summary>None until an invited user sets their password.</summary>
    public string? PasswordHash { get; private set; }

    public Role Role { get; private set; }

    public UserStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// The person's own language tag, chosen in any switch while signed in (spec 0006, AC-7); none means
    /// the organization's default. Cleared when the organization removes that language (AC-8).
    /// </summary>
    public string? PreferredLanguage { get; private set; }

    public void ChooseLanguage(string tag) => PreferredLanguage = tag;

    /// <summary>Only an active login with a password signs in; any other gets the wrong-password answer (spec 0005, AC-5).</summary>
    public bool CanSignIn => Status == UserStatus.Active && PasswordHash is not null;

    /// <summary>Counts toward "at least one active Administrator" (spec 0005, Requirement 7).</summary>
    public bool IsActiveAdministrator => Status == UserStatus.Active && Role == Role.Admin;

    public static string Normalize(string email) => email.Trim().ToUpperInvariant();

    /// <summary>The invited person's own password, through their setup link (spec 0005, Requirement 3).</summary>
    public void SetPassword(string passwordHash)
    {
        if (Status != UserStatus.Invited)
        {
            throw new InvalidOperationException("Only an invited user sets a password through a setup link.");
        }

        PasswordHash = passwordHash;
        Status = UserStatus.Active;
    }

    public void ChangeRole(Role role)
    {
        if (Status == UserStatus.Deactivated)
        {
            throw new InvalidOperationException("A deactivated user's role does not change.");
        }

        Role = role;
    }

    public void Deactivate()
    {
        if (Status == UserStatus.Deactivated)
        {
            throw new InvalidOperationException("The user is already deactivated.");
        }

        Status = UserStatus.Deactivated;
    }

    /// <summary>Back to active with the existing password, or to invited when none was ever set (Requirement 6).</summary>
    public void Reactivate()
    {
        if (Status != UserStatus.Deactivated)
        {
            throw new InvalidOperationException("Only a deactivated user is reactivated.");
        }

        Status = PasswordHash is null ? UserStatus.Invited : UserStatus.Active;
    }
}
