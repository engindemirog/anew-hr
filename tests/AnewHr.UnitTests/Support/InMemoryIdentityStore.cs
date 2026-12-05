using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;

namespace AnewHr.UnitTests.Support;

/// <summary>An in-memory stand-in for the persistence ports; changes become visible on save, as with EF.</summary>
public sealed class InMemoryIdentityStore :
    ITenantRepository, IUserRepository, ISessionRepository, ISignInThrottleRepository, ISignInDirectory, IUnitOfWork,
    ISecondFactorRepository, ISetupLinkRepository, ISetupLinkDirectory, IUserChangeLog, IAdministratorGuard
{
    private readonly List<object> _pending = [];

    public List<Tenant> Tenants { get; } = [];

    public List<User> Users { get; } = [];

    public List<Session> Sessions { get; } = [];

    public List<SignInThrottle> Throttles { get; } = [];

    public List<SecondFactor> SecondFactors { get; } = [];

    public List<RecoveryCode> RecoveryCodes { get; } = [];

    public List<SetupLink> SetupLinks { get; } = [];

    public List<UserChangeRecord> ChangeRecords { get; } = [];

    /// <summary>The organizations whose lock was taken, in order (spec 0005, AC-8).</summary>
    public List<Guid> OrganizationLocks { get; } = [];

    public int Saves { get; private set; }

    public void Add(SetupLink link) => _pending.Add(link);

    public Task ReplaceUnusedAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SetupLinks.FindAll(l => l.UserId == userId && l.UsedAt is null && l.ReplacedAt is null).ForEach(l => l.Replace(now));
        return Task.CompletedTask;
    }

    public Task<SetupLink?> TryUseAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SetupLink? link = SetupLinks.Find(l => l.TokenHash == tokenHash);
        bool invited = link is not null && Users.Exists(u => u.Id == link.UserId && u.Status == UserStatus.Invited);
        return Task.FromResult(invited && link!.TryUse(now) ? link : null);
    }

    public void Append(UserChangeRecord record) => _pending.Add(record);

    public Task LockOrganizationAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        OrganizationLocks.Add(tenantId);
        return Task.CompletedTask;
    }

    /// <summary>The users whose row was locked for update, in order (review round 1, H-1).</summary>
    public List<Guid> UserLocks { get; } = [];

    public Task LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        UserLocks.Add(userId);
        return Task.CompletedTask;
    }

    public Task<User?> ReadUserForSessionAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Users.Find(u => u.Id == userId));

    public Task<bool> HasAnotherActiveAdministratorAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Exists(u => u.Id != userId && u.IsActiveAdministrator));

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(Tenants.Count > 0);

    public void AddFirstTenant(Tenant tenant) => _pending.Add(tenant);

    public Task<Tenant?> FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Tenants.Find(t => t.Id == id));

    public void Add(User user) => _pending.Add(user);

    Task<User?> IUserRepository.FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Users.Find(u => u.Id == id));

    public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<User>>(Users);

    public void Add(Session session) => _pending.Add(session);

    Task<Session?> ISessionRepository.FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Sessions.Find(s => s.Id == id));

    public Task<int> EndAllForUserAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<Session> live = Sessions.FindAll(s => s.UserId == userId && s.EndedAt is null);
        live.ForEach(s => s.End(now));
        return Task.FromResult(live.Count);
    }

    public Task<int> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SignInThrottle? throttle = Throttles.Find(t => t.NormalizedEmail == normalizedEmail);
        if (throttle is null)
        {
            throttle = new SignInThrottle(normalizedEmail);
            Throttles.Add(throttle);
        }

        return Task.FromResult(throttle.ReserveAttempt(now));
    }

    public Task LockAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Throttles.Find(t => t.NormalizedEmail == normalizedEmail)?.LockFrom(now);
        return Task.CompletedTask;
    }

    public Task ForgiveAttemptAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        Throttles.Find(t => t.NormalizedEmail == normalizedEmail)?.Forgive();
        return Task.CompletedTask;
    }

    public Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        Throttles.Find(t => t.NormalizedEmail == normalizedEmail)?.Reset();
        return Task.CompletedTask;
    }

    public Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Find(u => u.NormalizedEmail == normalizedEmail));

    public Task<User?> FindUserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Users.Find(u => u.Id == userId));

    public Task<bool> HasEnabledSecondFactorAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(SecondFactors.Exists(f => f.UserId == userId && f.IsEnabled));

    public Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(Sessions.Find(s => s.CurrentTokenHash == tokenHash || s.PreviousTokenHash == tokenHash));

    public Task<bool> RotateSessionAsync(Guid sessionId, string presentedHash, string newHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Session? session = Sessions.Find(s => s.Id == sessionId && s.CurrentTokenHash == presentedHash && s.EndedAt is null);
        session?.Rotate(newHash, now);
        return Task.FromResult(session is not null);
    }

    public Task EndSessionAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Sessions.Find(s => s.Id == sessionId)?.End(now);
        return Task.CompletedTask;
    }

    Task<SecondFactor?> ISecondFactorRepository.FindAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(SecondFactors.Find(f => f.UserId == userId));

    public void Add(SecondFactor secondFactor) => _pending.Add(secondFactor);

    public Task<bool> TryReplacePendingSecretAsync(Guid userId, string protectedSecret, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SecondFactor? pending = SecondFactors.Find(f => f.UserId == userId && !f.IsEnabled);
        pending?.Replace(protectedSecret, now);
        return Task.FromResult(pending is not null);
    }

    public void AddRecoveryCodes(IEnumerable<RecoveryCode> recoveryCodes) => _pending.AddRange(recoveryCodes);

    public Task<int> CountUnusedRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(RecoveryCodes.Count(c => c.UserId == userId && c.UsedAt is null));

    public Task<bool> TryAcceptStepAsync(Guid userId, long step, CancellationToken cancellationToken) =>
        Task.FromResult(SecondFactors.Find(f => f.UserId == userId)?.TryAcceptStep(step) ?? false);

    public Task<bool> TryEnableAsync(Guid userId, string verifiedProtectedSecret, long step, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult(SecondFactors.Find(f => f.UserId == userId && f.ProtectedSecret == verifiedProtectedSecret)?.TryEnable(step, now) ?? false);

    public Task<bool> TryUseRecoveryCodeAsync(Guid userId, string hash, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult(RecoveryCodes.Find(c => c.UserId == userId && c.Hash == hash && c.UsedAt is null)?.TryUse(now) ?? false);

    public Task<bool> TryResetAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (SecondFactors.RemoveAll(f => f.UserId == userId && f.IsEnabled) != 1)
        {
            return Task.FromResult(false);
        }

        RecoveryCodes.RemoveAll(c => c.UserId == userId);
        return Task.FromResult(true);
    }

    public Task RemoveAsync(Guid userId, CancellationToken cancellationToken)
    {
        RecoveryCodes.RemoveAll(c => c.UserId == userId);
        SecondFactors.RemoveAll(f => f.UserId == userId);
        return Task.CompletedTask;
    }

    public Task<bool> TryCompleteSessionAsync(Guid sessionId, string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Session? session = Sessions.Find(s => s.Id == sessionId && !s.IsComplete && s.IsActiveAt(now));
        session?.Complete(tokenHash, now);
        return Task.FromResult(session is not null);
    }

    // Never handed to the engine gateway: only its own store reads these (spec 0014, B-85 guard).
    public bool HasOpenTransaction => false;

    public bool HasPendingChanges => false;

    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) => work(cancellationToken);

    /// <summary>Set to make the next save collide, as a concurrent setup would.</summary>
    public bool CollideOnNextSave { get; set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (CollideOnNextSave)
        {
            CollideOnNextSave = false;
            _pending.Clear();
            throw new ConflictException(ConflictException.Concurrent);
        }

        foreach (object entity in _pending)
        {
            switch (entity)
            {
                case Tenant t: Tenants.Add(t); break;
                case User u: Users.Add(u); break;
                case Session s: Sessions.Add(s); break;
                case SecondFactor f: SecondFactors.Add(f); break;
                case RecoveryCode c: RecoveryCodes.Add(c); break;
                case SetupLink l: SetupLinks.Add(l); break;
                case UserChangeRecord r: ChangeRecords.Add(r); break;
            }
        }

        _pending.Clear();
        Saves++;
        return Task.CompletedTask;
    }
}

/// <summary>A reversible stand-in hash, so tests can tell a hash from the password without PBKDF2's cost.</summary>
public sealed class FakePasswordHasher : IPasswordHasher
{
    public int NothingVerifications { get; private set; }

    public string Hash(string password) => "hashed:" + new string(password.Reverse().ToArray());

    public bool Verify(string passwordHash, string password) => passwordHash == Hash(password);

    public void VerifyAgainstNothing(string password) => NothingVerifications++;
}

public sealed class FakeSessionTokenFactory : ISessionTokenFactory
{
    private int _next;

    public SessionToken Create()
    {
        string token = $"token-{++_next}";
        return new SessionToken(token, HashOf(token));
    }

    public string HashOf(string token) => "hash:" + token;
}

public sealed class FakeAccessTokenIssuer(TimeProvider timeProvider) : IAccessTokenIssuer
{
    public AccessToken Issue(User user, Guid sessionId) =>
        new($"access:{user.Id}:{sessionId}", timeProvider.GetUtcNow() + IAccessTokenIssuer.Lifetime);
}

public sealed class FakeCurrentUser : ICurrentUser
{
    public static FakeCurrentUser Nobody => new();

    public static FakeCurrentUser As(Role role, Guid? tenantId = null, Guid? sessionId = null) => new()
    {
        UserId = Guid.NewGuid(),
        TenantId = tenantId ?? Guid.NewGuid(),
        SessionId = sessionId ?? Guid.NewGuid(),
        Role = role,
    };

    public bool IsAuthenticated => UserId is not null && TenantId is not null && Role is not null;

    public Guid? UserId { get; init; }

    public Guid? TenantId { get; init; }

    public Guid? SessionId { get; init; }

    public Role? Role { get; init; }
}
