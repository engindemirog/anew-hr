using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// Which of the organization's positions a request may see (spec 0008, Requirement 8): all of them, or
/// only those naming one Hiring Manager. Applied in the query itself, so a position outside it is not
/// found exactly as an unknown one.
/// </summary>
public readonly record struct PositionScope(Guid? OnlyHiringManagerUserId)
{
    public static PositionScope All => new(null);

    public static PositionScope NamingHiringManager(Guid userId) => new(userId);
}

/// <summary>Positions of the current tenant only (tenant filter, A7).</summary>
public interface IPositionRepository
{
    void Add(Position position);

    /// <summary>
    /// Holds the position's row until the transaction ends (<c>SELECT … FOR UPDATE</c>, the tenant written
    /// explicitly), so changes to one position and its criteria queue up in one order: the position row,
    /// then its criteria, then the record (plan 0009, Risks). An id outside the organization holds nothing.
    /// </summary>
    Task LockAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The position, tracked for a change, with its criteria on the list, if it is inside <paramref name="scope"/>.</summary>
    Task<Position?> FindAsync(Guid id, PositionScope scope, CancellationToken cancellationToken);

    /// <summary>Newest first by business id: year, then number, descending (spec 0008, Requirement 4; VERIFY round 1, L-1).</summary>
    Task<IReadOnlyList<Position>> ListAsync(PositionScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// The version the position was loaded with: it changes with every saved change, so a change based on
    /// an older one is refused (spec 0008, Requirement 7).
    /// </summary>
    uint VersionOf(Position position);
}
