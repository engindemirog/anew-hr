using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// The organization's row lock (<c>SELECT … FOR UPDATE</c>) serializes the changes that can remove an
/// Administrator. A conditional update that counts the others would not be enough: under READ
/// COMMITTED two such statements each still see the other Administrator (plan 0005, Risks).
/// </summary>
internal sealed class AdministratorGuard(AnewHrDbContext context) : IAdministratorGuard
{
    public async Task LockOrganizationAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The organization lock only holds inside a transaction.");
        }

        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {tenantId} FOR UPDATE", cancellationToken);
    }

    public async Task LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The user lock only holds inside a transaction.");
        }

        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM users WHERE id = {userId} FOR UPDATE", cancellationToken);
    }

    public Task<bool> HasAnotherActiveAdministratorAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Users.AnyAsync(u => u.Id != userId && u.Role == Role.Admin && u.Status == UserStatus.Active, cancellationToken);
}
