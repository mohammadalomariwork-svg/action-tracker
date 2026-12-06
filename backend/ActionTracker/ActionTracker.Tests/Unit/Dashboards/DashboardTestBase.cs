using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.Services;
using ActionTracker.Application.Permissions;
using ActionTracker.Application.Permissions.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using DashboardEntity = ActionTracker.Domain.Entities.Dashboard;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// Shared fixture for the WO-2026-11 D-1 tests: an InMemory context whose query
/// filters read a switchable current user, with the <b>real</b> access rules — the
/// real <see cref="WorkspaceAccessResolver"/> and <see cref="EffectivePermissionService"/>
/// over ASP.NET Identity — so "never wider than the user's own access" is measured
/// against the same code the application uses. Everything is seeded in system context.
/// </summary>
public abstract class DashboardTestBase : IDisposable
{
    protected readonly AppDbContext Db;
    protected readonly UserManager<ApplicationUser> UserManager;
    private string? _currentUserId;

    /// <summary>The request user the query filters (and the analytics) read; switched by <see cref="As{T}"/>.</summary>
    protected readonly ICurrentUserService CurrentUser;

    protected DashboardTestBase()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _currentUserId);
        CurrentUser = currentUser.Object;
        Db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            currentUser.Object);
        UserManager = new UserManager<ApplicationUser>(
            new UserStore<ApplicationUser>(Db), Options.Create(new IdentityOptions()), new PasswordHasher<ApplicationUser>(),
            Array.Empty<IUserValidator<ApplicationUser>>(), Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
            NullLogger<UserManager<ApplicationUser>>.Instance);
    }

    public void Dispose()
    {
        UserManager.Dispose();
        Db.Dispose();
    }

    // ── Services (real dependencies) ─────────────────────────────────────────

    protected WorkspaceAccessResolver Access() => new(Db, UserManager);

    protected DashboardViewerService Viewer() =>
        new(Db, Access(), new EffectivePermissionService(Db, UserManager, NullLogger<EffectivePermissionService>.Instance));

    protected EffectivePermissionService Permissions() => new(Db, UserManager, NullLogger<EffectivePermissionService>.Instance);

    protected DashboardAdminService Admin() => new(Db, Access(), Permissions(), new ActionTracker.Infrastructure.Services.DashboardVersionLock(Db));

    protected UserGroupService Groups() => new(Db);

    /// <summary>Runs as <paramref name="user"/> (the query filters read the current user) on a clean tracker.</summary>
    protected async Task<T> As<T>(string user, Func<Task<T>> act)
    {
        var previous = _currentUserId;
        _currentUserId = user;
        Db.ChangeTracker.Clear();
        try { return await act(); }
        finally { _currentUserId = previous; Db.ChangeTracker.Clear(); }
    }

    protected Task As(string user, Func<Task> act) => As<bool>(user, async () => { await act(); return true; });

    private void Save()
    {
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    // ── Identity ─────────────────────────────────────────────────────────────

    /// <summary>The id of role <paramref name="name"/>, created when missing (any name — production has roles the seeder does not).</summary>
    protected string Role(string name)
    {
        var existing = Db.Roles.AsNoTracking().FirstOrDefault(r => r.Name == name);
        if (existing is not null) return existing.Id;
        var role = new IdentityRole(name) { NormalizedName = name.ToUpperInvariant() };
        Db.Roles.Add(role);
        Save();
        return role.Id;
    }

    protected string User(string id, params string[] roles) => User(id, true, roles);

    protected string User(string id, bool isActive, params string[] roles)
    {
        Db.Users.Add(new ApplicationUser
        {
            Id = id, UserName = id, NormalizedUserName = id.ToUpperInvariant(), Email = id + "@t.test",
            FirstName = id, LastName = "Test", IsActive = isActive, CreatedAt = DateTime.UtcNow,
        });
        Save();
        foreach (var role in roles) AddToRole(id, role);
        return id;
    }

    protected void AddToRole(string userId, string roleName)
    {
        var roleId = Role(roleName);
        Db.UserRoles.Add(new IdentityUserRole<string> { UserId = userId, RoleId = roleId });
        Save();
    }

    protected void SetActive(string userId, bool isActive)
    {
        var user = Db.Users.First(u => u.Id == userId);
        user.IsActive = isActive;
        Save();
    }

    /// <summary>A role grant, keyed by role name as <c>RolePermissions</c> is (area / action ids from the catalogue).</summary>
    protected void Grant(string roleName, string area, string action = "View")
    {
        Db.RolePermissions.Add(new RolePermission
        {
            Id = Guid.NewGuid(), RoleName = roleName, AreaName = area, ActionName = action,
            AreaId = AreaId(area), ActionId = ActionId(action), IsActive = true, CreatedBy = "test",
        });
        Save();
    }

    /// <summary>A user override that revokes <paramref name="area"/>.<paramref name="action"/>.</summary>
    protected void Revoke(string userId, string area, string action = "View")
    {
        Db.UserPermissionOverrides.Add(new UserPermissionOverride
        {
            Id = Guid.NewGuid(), UserId = userId, AreaName = area, ActionName = action,
            AreaId = AreaId(area), ActionId = ActionId(action), IsGranted = false, IsActive = true,
        });
        Save();
    }

    private static Guid AreaId(string area) => area switch
    {
        "Dashboard"           => PermissionCatalogSeeder.AreaDashboard,
        "StrategicPlans"      => PermissionCatalogSeeder.AreaStrategicPlans,
        "Projects"            => PermissionCatalogSeeder.AreaProjects,
        "Workspaces"          => PermissionCatalogSeeder.AreaWorkspaces,
        "ManagementDashboard" => PermissionCatalogSeeder.AreaManagementDashboard,
        "DashboardManagement" => PermissionCatalogSeeder.AreaDashboardManagement,
        "Roles"               => PermissionCatalogSeeder.AreaRoles,
        "UserManagement"      => PermissionCatalogSeeder.AreaUserManagement,
        "PermissionsManagement" => PermissionCatalogSeeder.AreaPermissionsManagement,
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, null),
    };

    private static Guid ActionId(string action) => action switch
    {
        "View"   => PermissionCatalogSeeder.ActionView,
        "Create" => PermissionCatalogSeeder.ActionCreate,
        "Edit"   => PermissionCatalogSeeder.ActionEdit,
        "Delete" => PermissionCatalogSeeder.ActionDelete,
        "Assign" => PermissionCatalogSeeder.ActionAssign,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };

    // ── Groups ───────────────────────────────────────────────────────────────

    protected Guid Group(string name, params string[] members)
    {
        var group = new UserGroup
        {
            Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant(), CreatedAt = DateTime.UtcNow,
        };
        foreach (var m in members) group.Members.Add(new UserGroupMember { UserGroupId = group.Id, UserId = m });
        Db.UserGroups.Add(group);
        Save();
        return group.Id;
    }

    // ── Dashboards ───────────────────────────────────────────────────────────

    protected Guid Dashboard(string name, bool active = true, bool system = false, int sortOrder = 0, bool deleted = false)
    {
        var d = new DashboardEntity
        {
            Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant(), IsActive = active,
            IsSystem = system, SystemKey = system ? "system." + name.ToLowerInvariant().Replace(' ', '-') : null,
            SortOrder = sortOrder, IsDeleted = deleted, CreatedAt = DateTime.UtcNow,
        };
        Db.Dashboards.Add(d);
        Save();
        return d.Id;
    }

    protected void Assign(Guid dashboardId, DashboardTargetType type, string targetId)
    {
        Db.DashboardAssignments.Add(new DashboardAssignment
        {
            Id = Guid.NewGuid(), DashboardId = dashboardId, TargetType = type, TargetId = targetId,
        });
        Save();
    }

    protected void AssignUser(Guid dashboardId, string userId) => Assign(dashboardId, DashboardTargetType.User, userId);
    protected void AssignRole(Guid dashboardId, string roleName) => Assign(dashboardId, DashboardTargetType.Role, Role(roleName));
    protected void AssignGroup(Guid dashboardId, Guid groupId) => Assign(dashboardId, DashboardTargetType.Group, groupId.ToString());

    protected Guid Widget(Guid dashboardId, string key, int sortOrder = 1, bool visible = true,
        params (DashboardTargetType Type, string Id)[] audience)
    {
        var w = new DashboardWidget
        {
            Id = Guid.NewGuid(), DashboardId = dashboardId, WidgetKey = key, SortOrder = sortOrder, ColSpan = 1,
            ConfigJson = "{}", IsVisible = visible, CreatedAt = DateTime.UtcNow,
        };
        Db.DashboardWidgets.Add(w);
        foreach (var (type, id) in audience)
            Db.DashboardWidgetAudiences.Add(new DashboardWidgetAudience
            {
                Id = Guid.NewGuid(), DashboardWidgetId = w.Id, TargetType = type, TargetId = id,
            });
        Save();
        return w.Id;
    }

    protected void LinkDashboard(Guid dashboardId, params Guid[] workspaceIds)
    {
        foreach (var ws in workspaceIds)
            Db.DashboardWorkspaces.Add(new DashboardWorkspace { DashboardId = dashboardId, WorkspaceId = ws });
        Save();
    }

    protected void LinkWidget(Guid widgetId, params Guid[] workspaceIds)
    {
        foreach (var ws in workspaceIds)
            Db.DashboardWidgetWorkspaces.Add(new DashboardWidgetWorkspace { DashboardWidgetId = widgetId, WorkspaceId = ws });
        Save();
    }

    // ── Workspaces and projects ──────────────────────────────────────────────

    protected Guid Workspace(string title, bool isPrivate = false, string[]? admins = null, string[]? members = null, bool isActive = true)
    {
        var ws = new Workspace
        {
            Id = Guid.NewGuid(), Title = title, OrganizationUnit = "Unit", IsPrivate = isPrivate,
            IsActive = isActive, CreatedAt = DateTime.UtcNow,
        };
        foreach (var a in admins ?? [])
            ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = a, AdminUserName = a });
        foreach (var m in members ?? [])
            ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = m, UserName = m });
        Db.Workspaces.Add(ws);
        Save();
        return ws.Id;
    }

    protected Guid Project(Guid workspaceId, string leadPm, params (string UserId, ProjectMemberRole Role)[] people)
    {
        var p = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-D1-" + Guid.NewGuid().ToString("N")[..6], Name = "D-1 project",
            WorkspaceId = workspaceId, ProjectType = ProjectType.Operational, Status = ProjectStatus.Active,
            Priority = ActionPriority.Medium, ProjectManagerUserId = leadPm,
            PlannedStartDate = new DateTime(2030, 6, 3), PlannedEndDate = new DateTime(2030, 6, 28), CreatedAt = DateTime.UtcNow,
        };
        foreach (var (userId, role) in people)
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = userId, Role = role });
        Db.Projects.Add(p);
        Save();
        Db.ResetProjectRoles();
        return p.Id;
    }
}
