namespace AnewHr.Application.Common.Security;

/// <summary>Creates single-use recovery codes; only their hash is stored (spec 0004, AC-5, AC-8).</summary>
public interface IRecoveryCodeFactory
{
    /// <summary><paramref name="count"/> distinct codes, readable as typed (e.g. <c>7KQ2M-X9D4P</c>).</summary>
    IReadOnlyList<string> Create(int count);

    /// <summary>The stored form of a code as a person types it: case, spaces and dashes do not matter.</summary>
    string HashOf(string code);
}
