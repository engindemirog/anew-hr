namespace AnewHr.Application.Common.Errors;

/// <summary>The signed-in person's role does not allow the operation, or the operation declares no access (default deny).</summary>
public sealed class AccessDeniedException() : Exception("auth.forbidden")
{
    public const string Code = "auth.forbidden";
}
