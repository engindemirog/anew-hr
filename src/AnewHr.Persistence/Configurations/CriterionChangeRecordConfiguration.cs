using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

/// <summary>The append-only record (S6): the migration adds a trigger that refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class CriterionChangeRecordConfiguration : IEntityTypeConfiguration<CriterionChangeRecord>
{
    public const string TableName = "criterion_change_records";

    public void Configure(EntityTypeBuilder<CriterionChangeRecord> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.TypeBefore).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.TypeAfter).HasConversion<string>().HasMaxLength(16);
        // Named explicitly: the first generated migration left these two get-only columns out (plan 0009, amendment).
        builder.Property(r => r.PlaceBefore);
        builder.Property(r => r.PlaceAfter);
        builder.HasIndex(r => new { r.TenantId, r.PositionId, r.At });
        builder.HasIndex(r => r.CriterionId);
        builder.HasOne<Position>().WithMany().HasForeignKey(r => r.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Criterion>().WithMany().HasForeignKey(r => r.CriterionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
