namespace AnewHr.Application.Common.Errors;

/// <summary>The caller is not (or no longer) signed in, or the credentials were refused. Carries a stable code the web app translates.</summary>
public sealed class AuthenticationFailedException(string code) : Exception(code)
{
    public const string InvalidCredentials = "auth.invalid-credentials";
    public const string Locked = "auth.locked";
    public const string SessionRequired = "auth.session-required";
    public const string SessionEnded = "auth.session-ended";

    /// <summary>The session's password is proven, but its code or its enrolment is still due (spec 0004).</summary>
    public const string SecondFactorRequired = "auth.second-factor-required";

    /// <summary>A one-time code or recovery code was refused (spec 0004).</summary>
    public const string InvalidCode = "auth.invalid-code";

    public string Code { get; } = code;
}
