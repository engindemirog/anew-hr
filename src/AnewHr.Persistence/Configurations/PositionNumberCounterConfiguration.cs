using AnewHr.Domain.Common;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The last position number an organization gave in a year (spec 0008, AC-1, AC-2). Only
/// <see cref="Repositories.PositionNumberAllocator"/> writes it, in one atomic statement.
/// </summary>
internal sealed class PositionNumberCounter : ITenantOwned
{
    public Guid TenantId { get; private set; }

    public int Year { get; private set; }

    public int LastNumber { get; private set; }
}

internal sealed class PositionNumberCounterConfiguration : IEntityTypeConfiguration<PositionNumberCounter>
{
    public const string TableName = "position_number_counters";

    public void Configure(EntityTypeBuilder<PositionNumberCounter> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(c => new { c.TenantId, c.Year });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
