namespace AnewHr.Domain.Audit;

/// <summary>The changes to a user that are put on record (spec 0005, Requirement 9).</summary>
public enum UserChangeKind
{
    UserAdded,
    SetupLinkIssued,
    PasswordSet,
    RoleChanged,
    Deactivated,
    Reactivated,

    /// <summary>An Administrator reset the user's second factor (spec 0007).</summary>
    SecondFactorReset,
}
