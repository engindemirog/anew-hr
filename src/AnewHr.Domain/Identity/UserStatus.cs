namespace AnewHr.Domain.Identity;

/// <summary>Where a login stands (spec 0005). Users are never deleted: their name stays on past records.</summary>
public enum UserStatus
{
    /// <summary>Added by an Administrator; signs in only after setting a password through a setup link.</summary>
    Invited,

    /// <summary>Signs in with their password.</summary>
    Active,

    /// <summary>Stopped by an Administrator: no session continues and sign-in answers like a wrong password.</summary>
    Deactivated,
}
