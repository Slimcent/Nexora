using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Configurations.Identity;

internal static class TrackerProperties
{
    internal static void Configure<TEntity>(EntityTypeBuilder<TEntity> builder) where TEntity : class, ITracker
    {
        builder.Property<bool>(nameof(ITracker.Active)).IsRequired();
        builder.Property<string?>(nameof(ITracker.CreatedBy)).HasMaxLength(36).IsUnicode(false);
        builder.Property<string?>(nameof(ITracker.UpdatedBy)).HasMaxLength(36).IsUnicode(false);
        builder.Property<DateTime>(nameof(ITracker.CreatedAt)).IsRequired()
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        builder.Property<DateTime>(nameof(ITracker.UpdatedAt)).IsRequired()
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
