namespace AnewHr.Application.Common.Errors;

/// <summary>
/// One application of a bulk move that could not move, and why (spec 0020, Requirement 4, AC-5).
/// <see cref="BusinessId"/> is given only for an application found in the person's scope; an unknown id, another
/// organization's or a position the person does not see answers <c>applications.not-found</c> with the id as sent,
/// revealing nothing (S2, S4).
/// </summary>
public sealed record BulkMoveRefusal(Guid ApplicationId, string? BusinessId, string Code);

/// <summary>A bulk move refused whole (spec 0020, AC-5): nothing moved, nothing was written; the list names every refused application.</summary>
public sealed class BulkMoveRefusedException(IReadOnlyList<BulkMoveRefusal> refused) : Exception(Code)
{
    public const string Code = "applications.bulk-refused";

    public IReadOnlyList<BulkMoveRefusal> Refused { get; } = refused;
}
