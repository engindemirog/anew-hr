using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class SetupLinkRepository(AnewHrDbContext context) : ISetupLinkRepository
{
    public void Add(SetupLink link) => context.SetupLinks.Add(link);

    public Task ReplaceUnusedAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.SetupLinks
            .Where(l => l.UserId == userId && l.UsedAt == null && l.ReplacedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.ReplacedAt, now), cancellationToken);
}
