using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>Identity's published read port (A5): ids and names of the current tenant's staff, read only.</summary>
internal sealed class StaffDirectory(AnewHrDbContext context) : IStaffDirectory
{
    public Task<bool> IsActiveHiringManagerAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Users.AnyAsync(u => u.Id == userId && u.Role == Role.HiringManager && u.Status == UserStatus.Active, cancellationToken);

    public async Task<IReadOnlyList<StaffMember>> ListActiveHiringManagersAsync(CancellationToken cancellationToken) =>
        await context.Users.AsNoTracking()
            .Where(u => u.Role == Role.HiringManager && u.Status == UserStatus.Active)
            .OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Select(u => new StaffMember(u.Id, u.FullName))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> FullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        await context.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
}
