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
}
