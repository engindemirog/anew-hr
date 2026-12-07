using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Common.Security;

/// <summary>
/// The integration API's door (spec 0023, AC-5, AC-8, AC-9), registered before every other behaviour and acting on
/// <see cref="IIntegrationRequest"/> only. In order, with the clock read once:
/// <list type="number">
/// <item>the presented key: missing, malformed, unknown, wrong secret, revoked or expired all end in one
/// <see cref="AuthenticationFailedException"/> with <see cref="AuthenticationFailedException.IntegrationKeyInvalid"/> — one code, one answer, no hint which. The
/// presented secret is always hashed once and compared in constant time, against the stored hash or the hasher's dummy
/// hash, so an unknown public identifier costs the same hashing work as a known one. A request that also carries a
/// signed-in person (a staff principal) is the same refusal, after the same work (fix round 1, review L-3): the
/// integration path reads no staff token, and should one ever be read there, a key and a person never act together;</item>
/// <item>the key's rate limit → <see cref="RateLimitedException"/> (429);</item>
/// <item>the request's permission → <see cref="AccessDeniedException"/> (403);</item>
/// <item>then the verified caller is recorded (<see cref="IntegrationCaller.Verified"/>): the tenant filter and the handler
/// read the organization from it, never from the request.</item>
/// </list>
/// No line is logged here: nothing of the key reaches a log (AC-9).
/// </summary>
public sealed class IntegrationRequestAuthorizationBehavior<TRequest, TResponse>(
    IIntegrationCredential credential,
    IIntegrationKeyDirectory directory,
    IIntegrationKeyHasher hasher,
    IIntegrationRateLimiter limiter,
    IntegrationCaller caller,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <summary>Hashed when nothing usable was presented, so even that path does one hash.</summary>
    private static readonly byte[] NoSecret = new byte[IntegrationKeyText.SecretBytes];

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not IIntegrationRequest integration)
        {
            return await next(cancellationToken);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        IntegrationKeyText? presented = credential.Presented;
        StoredIntegrationKey? stored = presented is null ? null : await directory.FindAsync(presented.PublicId, cancellationToken);
        bool matches = SecretMatches(stored, presented);
        if (stored is null || !matches || !stored.IsActiveAt(now) || currentUser.IsAuthenticated)
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.IntegrationKeyInvalid);
        }

        if (!limiter.TryAcquire(stored.KeyId, now, out TimeSpan retryAfter))
        {
            throw new RateLimitedException(retryAfter);
        }

        if (!stored.Allows(integration.Permission))
        {
            throw new AccessDeniedException();
        }

        caller.Verified(stored.KeyId, stored.TenantId);
        return await next(cancellationToken);
    }

    /// <summary>Exactly one hash and one constant-time comparison on every path; an unknown key is compared with the dummy hash and still fails.</summary>
    private bool SecretMatches(StoredIntegrationKey? stored, IntegrationKeyText? presented)
    {
        ReadOnlySpan<byte> secret = presented is null ? NoSecret : presented.Secret;
        bool matches = hasher.Matches(stored is null ? hasher.DummyHash : stored.SecretHash, secret);
        return stored is not null && matches;
    }
}
