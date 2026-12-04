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

    /// <summary>The position, tracked for a change, if it is inside <paramref name="scope"/>.</summary>
    Task<Position?> FindAsync(Guid id, PositionScope scope, CancellationToken cancellationToken);

    /// <summary>Newest first (spec 0008, Requirement 4).</summary>
    Task<IReadOnlyList<Position>> ListAsync(PositionScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// The version the position was loaded with: it changes with every saved change, so a change based on
    /// an older one is refused (spec 0008, Requirement 7).
    /// </summary>
    uint VersionOf(Position position);
}
