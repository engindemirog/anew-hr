using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>How far a sign-in has come (spec 0004).</summary>
public enum SessionStage
{
    /// <summary>Signed in: password and, where needed, the second factor proven.</summary>
    Complete,

    /// <summary>Password proven; the one-time code or a recovery code is still due.</summary>
    PendingSecondFactor,

    /// <summary>Password proven by a mandatory role without a second factor; enrolment is due.</summary>
    PendingEnrolment,
}

/// <summary>
/// A signed-in device. Its session token is single-use: continuing the session replaces it, and
/// presenting the replaced token again ends the session (spec 0002, AC-7). Only token hashes are stored.
/// A pending session (spec 0004) waits for its second step; its token is never handed out, and it
/// ends by itself after <see cref="SecondFactorPolicy.PendingLimit"/>.
/// </summary>
public sealed class Session : ITenantOwned
{
    /// <summary>A session unused for this long has ended (spec 0002, Requirement 4).</summary>
    public static readonly TimeSpan IdleLimit = TimeSpan.FromDays(7);

    private Session()
    {
        CurrentTokenHash = string.Empty;
    }

    public Session(Guid id, Guid tenantId, Guid userId, string tokenHash, DateTimeOffset now)
        : this(id, tenantId, userId, tokenHash, now, SessionStage.Complete)
    {
    }

    public Session(Guid id, Guid tenantId, Guid userId, string tokenHash, DateTimeOffset now, SessionStage stage)
    {
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        CurrentTokenHash = tokenHash;
        CreatedAt = now;
        LastUsedAt = now;
        Stage = stage;
        PendingUntil = stage == SessionStage.Complete ? null : now + SecondFactorPolicy.PendingLimit;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string CurrentTokenHash { get; private set; }

    public string? PreviousTokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastUsedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public SessionStage Stage { get; private set; }

    /// <summary>When a pending session ends unless its second step is done; none once complete.</summary>
    public DateTimeOffset? PendingUntil { get; private set; }

    public bool IsComplete => Stage == SessionStage.Complete;

    public bool IsActiveAt(DateTimeOffset now) =>
        EndedAt is null && (IsComplete ? now - LastUsedAt < IdleLimit : now < PendingUntil);

    public void Rotate(string newTokenHash, DateTimeOffset now)
    {
        PreviousTokenHash = CurrentTokenHash;
        CurrentTokenHash = newTokenHash;
        LastUsedAt = now;
    }

    /// <summary>
    /// The second step is done: the session gets the token that is handed out (the pending one never
    /// was). The persistence layer performs this as one conditional update, so it happens once.
    /// </summary>
    public void Complete(string tokenHash, DateTimeOffset now)
    {
        Stage = SessionStage.Complete;
        PendingUntil = null;
        CurrentTokenHash = tokenHash;
        PreviousTokenHash = null;
        LastUsedAt = now;
    }

    public void End(DateTimeOffset now) => EndedAt ??= now;
}
