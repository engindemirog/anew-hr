namespace AnewHr.Application.Common.Errors;

/// <summary>The operation collides with the current state (e.g. setup on an installation that already has a tenant).</summary>
public sealed class ConflictException(string code) : Exception(code)
{
    public const string SetupAlreadyDone = "setup.already-done";
    public const string Concurrent = "conflict";

    public string Code { get; } = code;
}
