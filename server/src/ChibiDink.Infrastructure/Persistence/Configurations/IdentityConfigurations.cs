using ChibiDink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChibiDink.Infrastructure.Persistence.Configurations;

internal sealed class SignupInviteConfiguration : IEntityTypeConfiguration<SignupInvite>
{
    public void Configure(EntityTypeBuilder<SignupInvite> b)
    {
        b.ToTable("SignupInvites");
        b.HasKey(i => i.Code);
        b.Property(i => i.Code).HasMaxLength(32);
        // Removing the admin removes their links; removing the account a link made frees the link again.
        b.HasOne<AppUser>().WithMany().HasForeignKey(i => i.CreatedById).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AppUser>().WithMany().HasForeignKey(i => i.UsedById).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(i => i.CreatedAt);
    }
}

internal sealed class ManagerConfiguration : IEntityTypeConfiguration<Manager>
{
    public void Configure(EntityTypeBuilder<Manager> b)
    {
        b.ToTable("Managers");
        b.HasKey(m => m.UserId);
        b.HasOne<AppUser>().WithOne().HasForeignKey<Manager>(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
