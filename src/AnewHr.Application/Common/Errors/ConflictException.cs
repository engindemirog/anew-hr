namespace AnewHr.Application.Common.Errors;

/// <summary>The operation collides with the current state (e.g. setup on an installation that already has a tenant).</summary>
public sealed class ConflictException(string code) : Exception(code)
{
    public const string SetupAlreadyDone = "setup.already-done";
    public const string Concurrent = "conflict";

    /// <summary>Enrolment was asked for while the second factor is already on (spec 0004).</summary>
    public const string SecondFactorAlreadyOn = "second-factor.already-on";

    /// <summary>Confirmation or switching off was asked for while there is nothing to confirm or switch off.</summary>
    public const string SecondFactorOff = "second-factor.off";

    /// <summary>An Administrator or HR Manager cannot switch the second factor off (spec 0004, Requirement 4).</summary>
    public const string SecondFactorMandatory = "second-factor.mandatory";

    /// <summary>The e-mail address is already used by a user of any organization (spec 0005, Requirement 2).</summary>
    public const string EmailTaken = "users.email-taken";

    /// <summary>The change would leave the organization without an active Administrator (spec 0005, Requirement 7).</summary>
    public const string LastAdministrator = "users.last-administrator";

    /// <summary>Administrators neither change their own role nor deactivate themselves (spec 0005, Requirement 7).</summary>
    public const string SelfChange = "users.self-change";

    /// <summary>A setup link is issued only for an invited user (spec 0005, Requirement 3).</summary>
    public const string NotInvited = "users.not-invited";

    /// <summary>The user is deactivated: no role change, no second deactivation (spec 0005, Requirements 5 and 6).</summary>
    public const string Deactivated = "users.deactivated";

    /// <summary>Only a deactivated user is reactivated.</summary>
    public const string NotDeactivated = "users.not-deactivated";

    /// <summary>The setup link is used, expired, replaced or its user deactivated: one answer for all (spec 0005, AC-4).</summary>
    public const string SetupLinkInvalid = "setup-link.invalid";

    public string Code { get; } = code;
}
