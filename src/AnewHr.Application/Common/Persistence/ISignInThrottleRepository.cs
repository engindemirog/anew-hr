using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

public interface ISignInThrottleRepository
{
    Task<SignInThrottle?> FindAsync(string normalizedEmail, CancellationToken cancellationToken);

    void Add(SignInThrottle throttle);
}
