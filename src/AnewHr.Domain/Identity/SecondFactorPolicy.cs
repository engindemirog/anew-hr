namespace AnewHr.Domain.Identity;

/// <summary>The rules of the one-time-code second factor (spec 0004; docs/security.md).</summary>
public static class SecondFactorPolicy
{
    /// <summary>A code changes every 30 seconds (RFC 6238).</summary>
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(30);

    /// <summary>One step of clock drift is accepted either way (Requirement 5).</summary>
    public const int AcceptedDriftSteps = 1;

    public const int CodeDigits = 6;

    public const int RecoveryCodeCount = 10;

    /// <summary>How long a password-proven session may wait for its code or its enrolment.</summary>
    public static readonly TimeSpan PendingLimit = TimeSpan.FromMinutes(5);

    /// <summary>Administrators and HR Managers cannot work without the second factor (Requirement 2).</summary>
    public static bool IsMandatoryFor(Role role) => role is Role.Admin or Role.HrManager;
}
