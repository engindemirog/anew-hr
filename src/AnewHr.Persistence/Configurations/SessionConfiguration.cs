using AnewHr.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AnewHr.Persistence.Configurations;

internal sealed class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.ToTable("sessions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.CurrentTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(s => s.PreviousTokenHash).HasMaxLength(64);
        builder.HasIndex(s => s.CurrentTokenHash).IsUnique();
        builder.HasIndex(s => s.PreviousTokenHash).IsUnique();
        builder.Property(s => s.Stage).HasConversion<string>().HasMaxLength(32);
        builder.Ignore(s => s.IsComplete);
        builder.HasIndex(s => s.TenantId);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
