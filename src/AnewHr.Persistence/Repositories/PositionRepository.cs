using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Configurations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class PositionRepository(AnewHrDbContext context) : IPositionRepository
{
    public void Add(Position position) => context.Positions.Add(position);

    /// <summary>Raw SQL skips the tenant filter, so the tenant is written explicitly (A7; docs/conventions.md, Known traps).</summary>
    public async Task LockAsync(Guid id, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM positions WHERE id = {id} AND tenant_id = {context.CurrentTenantId} FOR UPDATE", cancellationToken);

    /// <summary>With the criteria on the list only: removed ones are kept for their records, never loaded (spec 0009).</summary>
    public Task<Position?> FindAsync(Guid id, PositionScope scope, CancellationToken cancellationToken) =>
        InScope(context.Positions, scope)
            .Include(p => p.Criteria.Where(c => c.RemovedAt == null))
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Position>> ListAsync(PositionScope scope, CancellationToken cancellationToken) =>
        await InScope(context.Positions.AsNoTracking(), scope)
            .OrderByDescending(p => p.Year).ThenByDescending(p => p.Number) // newest first by business number, deterministic (VERIFY round 1, L-1)
            .ToListAsync(cancellationToken);

    public uint VersionOf(Position position) => context.Entry(position).Property<uint>(PositionConfiguration.Version).CurrentValue;

    /// <summary>The row rule in the query itself (spec 0008, Requirement 8), on top of the tenant filter (A7).</summary>
    private static IQueryable<Position> InScope(IQueryable<Position> positions, PositionScope scope) =>
        scope.OnlyHiringManagerUserId is { } userId ? positions.Where(p => p.HiringManagerUserId == userId) : positions;
}
