namespace AnewHr.Persistence.Tenancy;

/// <summary>
/// A single row with a fixed key, written in the same transaction as the first tenant: two
/// concurrent setups collide on its primary key, so exactly one succeeds (spec 0002, AC-2).
/// </summary>
internal sealed class SetupLock
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public Guid TenantId { get; set; }
}
