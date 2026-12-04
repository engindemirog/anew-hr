using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Tenancy;

/// <summary>
/// Bypasses the tenant filter (A7) for the person who sets their password through a setup link: they
/// are not signed in, and the link's token is what identifies the tenant. Every lookup is by the
/// unique token hash or by that link's own user, never a list.
/// </summary>
internal sealed class SetupLinkDirectory(AnewHrDbContext context) : ISetupLinkDirectory
{
    public async Task<SetupLink?> TryUseAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        DateTimeOffset issuedAfter = now - SetupLink.Lifetime;

        // Rationale (A7): the token hash is unique across the installation. One conditional statement:
        // unused, not replaced, under 72 hours old, and its user still invited (spec 0005, AC-4).
        int used = await context.SetupLinks.IgnoreQueryFilters()
            .Where(l => l.TokenHash == tokenHash
                && l.UsedAt == null
                && l.ReplacedAt == null
                && l.IssuedAt > issuedAfter
                && context.Users.IgnoreQueryFilters().Any(u => u.Id == l.UserId && u.Status == UserStatus.Invited))
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.UsedAt, now), cancellationToken);
        return used == 1
            ? await context.SetupLinks.IgnoreQueryFilters().AsNoTracking().SingleAsync(l => l.TokenHash == tokenHash, cancellationToken)
            : null;
    }

    public Task<User?> FindUserAsync(Guid userId, CancellationToken cancellationToken) =>
        // Rationale (A7): the user of the link just used, found through that link.
        context.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
}
