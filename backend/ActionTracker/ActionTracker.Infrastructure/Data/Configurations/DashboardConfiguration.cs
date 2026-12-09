using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

// WO-2026-11 D-1 — dashboard definitions, assignments and user groups.
// Query filters (soft delete of Dashboards and UserGroups) live in AppDbContext.
// The link tables have no filter of their own and no navigation to Workspace:
// a link to a private workspace must never disappear from a read, or a
// dashboard linked only to it would look unlinked (= every workspace).

public class DashboardConfiguration : IEntityTypeConfiguration<Dashboard>
{
    public void Configure(EntityTypeBuilder<Dashboard> builder)
    {
        builder.ToTable("Dashboards");

        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(d => d.Name).IsRequired().HasMaxLength(100);
        builder.Property(d => d.NormalizedName).IsRequired().HasMaxLength(100);
        builder.Property(d => d.Description).HasMaxLength(1000);
        builder.Property(d => d.SystemKey).HasMaxLength(50);
        builder.Property(d => d.IsSystem).HasDefaultValue(false);
        builder.Property(d => d.IsActive).HasDefaultValue(true);
        builder.Property(d => d.IsDeleted).HasDefaultValue(false);
        builder.Property(d => d.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(d => d.CreatedByUserId).HasMaxLength(450);
        builder.Property(d => d.UpdatedByUserId).HasMaxLength(450);

        // One live dashboard per name, whatever the case; a deleted name may be used again.
        builder.HasIndex(d => d.NormalizedName)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // A system dashboard is found by its key (D-3 seeder), never by name.
        builder.HasIndex(d => d.SystemKey)
            .IsUnique()
            .HasFilter("[SystemKey] IS NOT NULL");

        // WO-2026-12 F-6 (AM-1): the pinned office workspace. Like the links: no navigation (never
        // read through the Workspace filter) and Restrict — workspaces are only deactivated.
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(d => d.OfficeWorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(d => d.OfficeWorkspaceId);

        // WO-2026-12 F-8: dashboard context. The database defaults are today's behaviour (no filter bar,
        // no parameter, A4) and let older code, which leaves the columns out of its INSERT, keep working.
        builder.Property(d => d.FilterDepartments).HasDefaultValue(false);
        builder.Property(d => d.FilterProjectType).HasDefaultValue(false);
        builder.Property(d => d.FilterRag).HasDefaultValue(false);
        builder.Property(d => d.FilterPeriod).HasDefaultValue(false);
        builder.Property(d => d.RequiredParameter).HasConversion<int>().HasDefaultValue(DashboardParameter.None);
        builder.Property(d => d.PrintPaperSize).HasConversion<int>().HasDefaultValue(DashboardPaperSize.A4Landscape);

        // Drill targets: other dashboards (or this one). No navigation; Restrict — dashboards are only soft-deleted.
        builder.HasOne<Dashboard>().WithMany().HasForeignKey(d => d.DepartmentDashboardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Dashboard>().WithMany().HasForeignKey(d => d.ProjectDashboardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Dashboard>().WithMany().HasForeignKey(d => d.TrackerDashboardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Dashboard>().WithMany().HasForeignKey(d => d.RoadmapDashboardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(d => d.DepartmentDashboardId);
        builder.HasIndex(d => d.ProjectDashboardId);
        builder.HasIndex(d => d.TrackerDashboardId);
        builder.HasIndex(d => d.RoadmapDashboardId);
    }
}

public class DashboardWidgetConfiguration : IEntityTypeConfiguration<DashboardWidget>
{
    public void Configure(EntityTypeBuilder<DashboardWidget> builder)
    {
        builder.ToTable("DashboardWidgets", t =>
            t.HasCheckConstraint("CK_DashboardWidgets_ColSpan", "[ColSpan] BETWEEN 1 AND 3"));

        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(w => w.WidgetKey).IsRequired().HasMaxLength(100);
        builder.Property(w => w.Title).HasMaxLength(100);
        builder.Property(w => w.ConfigJson).IsRequired().HasMaxLength(4000).HasDefaultValue("{}");
        builder.Property(w => w.ColSpan).HasDefaultValue(1);
        builder.Property(w => w.IsVisible).HasDefaultValue(true);
        builder.Property(w => w.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(w => w.CreatedByUserId).HasMaxLength(450);
        builder.Property(w => w.UpdatedByUserId).HasMaxLength(450);

        builder.HasOne(w => w.Dashboard)
            .WithMany(d => d.Widgets)
            .HasForeignKey(w => w.DashboardId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(w => new { w.DashboardId, w.SortOrder });
    }
}

public class DashboardAssignmentConfiguration : IEntityTypeConfiguration<DashboardAssignment>
{
    public void Configure(EntityTypeBuilder<DashboardAssignment> builder)
    {
        builder.ToTable("DashboardAssignments");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(a => a.TargetType).HasConversion<int>();
        builder.Property(a => a.TargetId).IsRequired().HasMaxLength(450);
        builder.Property(a => a.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(a => a.CreatedByUserId).HasMaxLength(450);

        builder.HasOne(a => a.Dashboard)
            .WithMany(d => d.Assignments)
            .HasForeignKey(a => a.DashboardId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(a => new { a.DashboardId, a.TargetType, a.TargetId }).IsUnique();

        // "Dashboards of this user / these roles / these groups".
        builder.HasIndex(a => new { a.TargetType, a.TargetId });
    }
}

public class DashboardWidgetAudienceConfiguration : IEntityTypeConfiguration<DashboardWidgetAudience>
{
    public void Configure(EntityTypeBuilder<DashboardWidgetAudience> builder)
    {
        builder.ToTable("DashboardWidgetAudiences");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(a => a.TargetType).HasConversion<int>();
        builder.Property(a => a.TargetId).IsRequired().HasMaxLength(450);
        builder.Property(a => a.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(a => a.CreatedByUserId).HasMaxLength(450);

        builder.HasOne(a => a.Widget)
            .WithMany(w => w.Audience)
            .HasForeignKey(a => a.DashboardWidgetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(a => new { a.DashboardWidgetId, a.TargetType, a.TargetId }).IsUnique();
    }
}

public class DashboardWorkspaceConfiguration : IEntityTypeConfiguration<DashboardWorkspace>
{
    public void Configure(EntityTypeBuilder<DashboardWorkspace> builder)
    {
        builder.ToTable("DashboardWorkspaces");

        builder.HasKey(x => new { x.DashboardId, x.WorkspaceId });
        builder.Property(x => x.AddedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(x => x.AddedByUserId).HasMaxLength(450);

        builder.HasOne(x => x.Dashboard)
            .WithMany(d => d.Workspaces)
            .HasForeignKey(x => x.DashboardId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict: workspaces are only soft-deleted; a link that vanished would widen the dashboard.
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.WorkspaceId);
    }
}

public class DashboardWidgetWorkspaceConfiguration : IEntityTypeConfiguration<DashboardWidgetWorkspace>
{
    public void Configure(EntityTypeBuilder<DashboardWidgetWorkspace> builder)
    {
        builder.ToTable("DashboardWidgetWorkspaces");

        builder.HasKey(x => new { x.DashboardWidgetId, x.WorkspaceId });
        builder.Property(x => x.AddedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(x => x.AddedByUserId).HasMaxLength(450);

        builder.HasOne(x => x.Widget)
            .WithMany(w => w.Workspaces)
            .HasForeignKey(x => x.DashboardWidgetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.WorkspaceId);
    }
}

public class UserGroupConfiguration : IEntityTypeConfiguration<UserGroup>
{
    public void Configure(EntityTypeBuilder<UserGroup> builder)
    {
        builder.ToTable("UserGroups");

        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(g => g.Name).IsRequired().HasMaxLength(100);
        builder.Property(g => g.NormalizedName).IsRequired().HasMaxLength(100);
        builder.Property(g => g.Description).HasMaxLength(500);
        builder.Property(g => g.IsDeleted).HasDefaultValue(false);
        builder.Property(g => g.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(g => g.CreatedByUserId).HasMaxLength(450);
        builder.Property(g => g.UpdatedByUserId).HasMaxLength(450);

        builder.HasIndex(g => g.NormalizedName)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
    }
}

public class UserGroupMemberConfiguration : IEntityTypeConfiguration<UserGroupMember>
{
    public void Configure(EntityTypeBuilder<UserGroupMember> builder)
    {
        builder.ToTable("UserGroupMembers");

        builder.HasKey(m => new { m.UserGroupId, m.UserId });
        builder.Property(m => m.UserId).IsRequired().HasMaxLength(450);
        builder.Property(m => m.AddedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(m => m.AddedByUserId).HasMaxLength(450);

        builder.HasOne(m => m.Group)
            .WithMany(g => g.Members)
            .HasForeignKey(m => m.UserGroupId)
            .OnDelete(DeleteBehavior.Cascade);

        // Users are never hard-deleted (deactivated instead); Restrict as for ProjectMembers.
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);

        // "Groups of this user".
        builder.HasIndex(m => m.UserId);
    }
}
