namespace AnewHr.Domain.Tenancy;

/// <summary>An organization using the system; the isolation boundary (BR-09).</summary>
public sealed class Tenant
{
    public const int NameMaxLength = 100;

    private Tenant()
    {
        Name = string.Empty;
    }

    public Tenant(Guid id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
