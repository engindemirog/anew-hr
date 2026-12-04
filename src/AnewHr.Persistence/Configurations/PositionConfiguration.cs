using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

internal sealed class PositionConfiguration : IEntityTypeConfiguration<Position>
{
    /// <summary>
    /// PostgreSQL's row version (<c>xmin</c>) as the concurrency token: it changes with every saved change,
    /// so a save based on an older one updates no row and fails (spec 0008, Requirement 7).
    /// </summary>
    public const string Version = "Version";

    /// <summary>The second line of defence behind the counter: one business id per organization (AC-2).</summary>
    public const string BusinessIdIndex = "ux_positions_tenant_id_business_id";

    public void Configure(EntityTypeBuilder<Position> builder)
    {
        builder.ToTable("positions");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.BusinessId).HasMaxLength(PositionBusinessId.MaxLength).IsRequired();
        builder.Property(p => p.Title).HasMaxLength(Position.TitleMaxLength).IsRequired();
        builder.Property(p => p.Unit).HasMaxLength(Position.UnitMaxLength).IsRequired();
        builder.Property(p => p.PostingText).HasMaxLength(Position.PostingTextMaxLength).IsRequired();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property<uint>(Version).IsRowVersion();
        builder.Ignore(p => p.HasPostingText);
        builder.Ignore(p => p.CanEdit);
        builder.Ignore(p => p.CanOpen);
        builder.Ignore(p => p.CanClose);
        builder.Ignore(p => p.CanReopen);

        // Spec 0009: the criteria belong to the position. Removed ones stay as rows (their records point at them);
        // the domain keeps them out of the list. Positions are never deleted, so nothing cascades.
        builder.Property(p => p.CriteriaRevision).HasDefaultValue(0);
        builder.HasMany(p => p.Criteria).WithOne().HasForeignKey(c => c.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(p => p.Criteria).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(p => new { p.TenantId, p.BusinessId }).IsUnique().HasDatabaseName(BusinessIdIndex);
        builder.HasIndex(p => new { p.TenantId, p.Year, p.Number }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.HiringManagerUserId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.HiringManagerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
