using AnewHr.Domain.Common;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>
/// The last candidate number an organization gave (spec 0010, AC-1, AC-2). Only
/// <see cref="Repositories.CandidateNumberAllocator"/> writes it, in one atomic statement.
/// </summary>
internal sealed class CandidateNumberCounter : ITenantOwned
{
    public Guid TenantId { get; private set; }

    public int LastNumber { get; private set; }
}

internal sealed class CandidateNumberCounterConfiguration : IEntityTypeConfiguration<CandidateNumberCounter>
{
    public const string TableName = "candidate_number_counters";

    public void Configure(EntityTypeBuilder<CandidateNumberCounter> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(c => c.TenantId);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
