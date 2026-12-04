namespace AnewHr.Application.Common.Security;

/// <summary>Creates single-use recovery codes; only their keyed hash is stored (spec 0004, AC-5, AC-8; review round 1, M-1).</summary>
public interface IRecoveryCodeFactory
{
    /// <summary><paramref name="count"/> distinct codes, readable as typed (e.g. <c>7KQ2M-X9D4P</c>).</summary>
    IReadOnlyList<string> Create(int count);

    /// <summary>
    /// The stored form of a user's code as a person types it (case, spaces and dashes do not matter):
    /// a keyed hash that cannot be reproduced from the database alone.
    /// </summary>
    string HashOf(Guid userId, string code);
}
