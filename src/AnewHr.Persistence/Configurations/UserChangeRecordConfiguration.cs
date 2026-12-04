using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>The append-only record (S6): the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class UserChangeRecordConfiguration : IEntityTypeConfiguration<UserChangeRecord>
{
    public const string TableName = "user_change_records";

    public void Configure(EntityTypeBuilder<UserChangeRecord> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(r => r.OldRole).HasConversion<string>().HasMaxLength(32);
        builder.Property(r => r.NewRole).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(r => new { r.TenantId, r.At });
        builder.HasIndex(r => r.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
