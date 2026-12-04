namespace AnewHr.Application.Common.Errors;

/// <summary>
/// The thing asked for does not exist in the signed-in person's organization. A record of another
/// organization answers exactly the same (S4, BR-09; spec 0005, AC-9).
/// </summary>
public sealed class NotFoundException() : Exception("not-found")
{
    public const string Code = "not-found";
}
