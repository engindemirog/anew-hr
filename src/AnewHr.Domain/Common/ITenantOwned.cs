namespace AnewHr.Domain.Common;

/// <summary>An entity that belongs to one tenant; the persistence layer filters it by the current tenant (A7, BR-09).</summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
