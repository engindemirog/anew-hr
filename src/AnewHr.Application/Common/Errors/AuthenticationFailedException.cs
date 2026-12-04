namespace AnewHr.Application.Common.Errors;

/// <summary>The caller is not (or no longer) signed in, or the credentials were refused. Carries a stable code the web app translates.</summary>
public sealed class AuthenticationFailedException(string code) : Exception(code)
{
    public const string InvalidCredentials = "auth.invalid-credentials";
    public const string Locked = "auth.locked";
    public const string SessionRequired = "auth.session-required";
    public const string SessionEnded = "auth.session-ended";

    public string Code { get; } = code;
}
