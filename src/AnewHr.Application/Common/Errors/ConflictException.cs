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

    public string Code { get; } = code;
}
