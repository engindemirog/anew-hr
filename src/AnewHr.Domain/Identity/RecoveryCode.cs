using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>A single-use way back in without the authenticator app. Only its hash is stored (AC-5, AC-8).</summary>
public sealed class RecoveryCode : ITenantOwned
{
    private RecoveryCode()
    {
        Hash = string.Empty;
    }

    public RecoveryCode(Guid id, Guid tenantId, Guid userId, string hash)
    {
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        Hash = hash;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string Hash { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Uses the code once (reference model of <c>TryUseRecoveryCodeAsync</c>).</summary>
    public bool TryUse(DateTimeOffset now)
    {
        if (UsedAt is not null)
        {
            return false;
        }

        UsedAt = now;
        return true;
    }
}
