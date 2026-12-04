using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

internal sealed class SignInThrottleRepository(AnewHrDbContext context) : ISignInThrottleRepository
{
    public async Task<SignInThrottle?> FindAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        await context.SignInThrottles.FindAsync([normalizedEmail], cancellationToken);

    public void Add(SignInThrottle throttle) => context.SignInThrottles.Add(throttle);
}
