using AnewHr.Domain.Tenancy;
using AnewHr.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

internal sealed class SetupLockConfiguration : IEntityTypeConfiguration<SetupLock>
{
    public void Configure(EntityTypeBuilder<SetupLock> builder)
    {
        builder.ToTable("setup_locks");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
