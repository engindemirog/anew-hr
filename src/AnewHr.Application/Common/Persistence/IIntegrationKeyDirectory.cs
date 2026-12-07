using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// What the key check needs of one stored key (spec 0023): its id, organization, secret hash, permissions and dates.
/// Never the key text (none is stored), never a name.
/// </summary>
public sealed record StoredIntegrationKey(Guid KeyId, Guid TenantId, byte[] SecretHash, bool ReadPositions, bool ReadApplications, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt)
{
    /// <summary>Not revoked, and refused from its expiry time on (AC-2: one second before it, the call succeeds).</summary>
    public bool IsActiveAt(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    public bool Allows(IntegrationPermission permission) => permission switch
    {
        IntegrationPermission.ReadPositions => ReadPositions,
        IntegrationPermission.ReadApplications => ReadApplications,
        _ => false,
    };

    /// <summary>The hash stays out of every text form.</summary>
    public override string ToString() => $"{nameof(StoredIntegrationKey)} {{ KeyId = {KeyId} }}";
}

/// <summary>
/// Finds a key by its public identifier across organizations: the only lookup before an organization is known, so it
/// bypasses the tenant filter (A7's listed bypass, <c>Persistence/Tenancy/IntegrationKeyDirectory</c>). The public
/// identifier is unique across the installation.
/// </summary>
public interface IIntegrationKeyDirectory
{
    Task<StoredIntegrationKey?> FindAsync(string publicId, CancellationToken cancellationToken);
}
