using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class StaffConfiguration : IEntityTypeConfiguration<Staff>
{
    public void Configure(EntityTypeBuilder<Staff> builder)
    {
        builder.ToTable("Staff");
        builder.HasKey(staff => staff.Id);

        builder.Property(staff => staff.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(staff => staff.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(staff => staff.JobTitle).HasMaxLength(120).IsUnicode();
        builder.HasIndex(staff => staff.UserId).IsUnique();

        builder.HasOne(staff => staff.User)
            .WithOne(user => user.Staff)
            .HasForeignKey<Staff>(staff => staff.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        TrackerProperties.Configure(builder);
    }
}
