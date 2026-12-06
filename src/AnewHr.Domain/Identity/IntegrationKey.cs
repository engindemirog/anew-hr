using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>
/// A non-human credential of one organization (spec 0023): another system reads masked recruiting data with it. It
/// holds the key's public identifier and a hash of its secret — never the key text, which is shown once and kept
/// nowhere. A key is never deleted or re-activated: revoked and expired keys stay listed.
/// </summary>
public sealed class IntegrationKey : ITenantOwned
{
    /// <summary>A name is 1–100 characters after trimming (counted as code points, as the database counts).</summary>
    public const int NameMaxLength = 100;

    /// <summary>At most 10 active keys per organization (spec 0023, Clarify); revoked and expired ones do not count.</summary>
    public const int MaxActive = 10;

    public const int PublicIdLength = 12;

    public const int SecretHashLength = 32;

    private IntegrationKey()
    {
        PublicId = Name = string.Empty;
        SecretHash = [];
    }

    public IntegrationKey(Guid id, Guid tenantId, string publicId, byte[] secretHash, string name, bool readPositions, bool readApplications, Guid createdByUserId, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        if (!readPositions && !readApplications)
        {
            throw new ArgumentException("A key holds at least one permission.", nameof(readPositions));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentException("A key expires after it is created.", nameof(expiresAt));
        }

        Id = id;
        TenantId = tenantId;
        PublicId = publicId;
        SecretHash = secretHash;
        Name = name;
        ReadPositions = readPositions;
        ReadApplications = readApplications;
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>The 12-character public identifier: unique across the installation, shown in the list.</summary>
    public string PublicId { get; private set; }

    /// <summary>SHA-256 of the secret's 32 bytes.</summary>
    public byte[] SecretHash { get; private set; }

    /// <summary>As written, trimmed; unique among the organization's active keys, case ignored.</summary>
    public string Name { get; private set; }

    public bool ReadPositions { get; private set; }

    public bool ReadApplications { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The key is refused from this time on.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public Guid? RevokedByUserId { get; private set; }

    public bool IsActiveAt(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    /// <summary>Neither the hash nor the name is printed.</summary>
    public override string ToString() => $"{nameof(IntegrationKey)} {{ Id = {Id}, PublicId = {PublicId} }}";
}
