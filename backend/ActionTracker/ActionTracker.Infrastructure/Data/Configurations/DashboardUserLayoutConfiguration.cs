using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

// WO-2026-15 DB-3 — each user's own widget order per dashboard. One row per (dashboard, user); no query filter
// (read only for the request user, after the dashboard was resolved for them); no soft delete — "Reset to the
// standard order" deletes the row.
public class DashboardUserLayoutConfiguration : IEntityTypeConfiguration<DashboardUserLayout>
{
    public const int MaxOrderJsonLength = 4000;

    public void Configure(EntityTypeBuilder<DashboardUserLayout> builder)
    {
        builder.ToTable("DashboardUserLayouts");

        builder.HasKey(l => new { l.DashboardId, l.UserId });
        builder.Property(l => l.UserId).IsRequired().HasMaxLength(450);
        builder.Property(l => l.OrderJson).IsRequired().HasMaxLength(MaxOrderJsonLength);
        builder.Property(l => l.UpdatedAt).IsRequired();

        // Dashboards are only soft-deleted; were one ever removed, its users' orders go with it.
        builder.HasOne<Dashboard>()
            .WithMany()
            .HasForeignKey(l => l.DashboardId)
            .OnDelete(DeleteBehavior.Cascade);

        // Users are never hard-deleted (deactivated instead); Restrict as for UserGroupMembers.
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(l => l.UserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.UserId);
    }
}
