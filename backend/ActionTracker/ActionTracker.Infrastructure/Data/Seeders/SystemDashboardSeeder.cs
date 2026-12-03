using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Infrastructure.Data.Seeders;

/// <summary>
/// Inserts the standard dashboards (<see cref="SystemDashboards"/>, WO-2026-11 D-3) that are missing,
/// each with its widgets and one assignment to everyone. Insert-only and idempotent: a dashboard is
/// found by its <see cref="Dashboard.SystemKey"/> in any state, and an existing one is never changed —
/// so an assignment an administrator removed stays removed.
/// </summary>
public static class SystemDashboardSeeder
{
    /// <summary>The tables the seeder needs; the startup skips it while one is missing.</summary>
    public static readonly Type[] RequiredEntities =
    [
        typeof(Dashboard), typeof(DashboardWidget), typeof(DashboardAssignment), typeof(DashboardWidgetAudience),
        typeof(IdentityRole),
    ];

    public static async Task SeedAsync(AppDbContext db, ILogger logger)
    {
        // Deleted ones count as existing (the query filter would hide them).
        var existing = await db.Dashboards.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.SystemKey != null)
            .Select(d => d.SystemKey!)
            .ToListAsync();
        var missing = SystemDashboards.All
            .Select((definition, index) => (Definition: definition, SortOrder: index + 1))
            .Where(x => !existing.Contains(x.Definition.SystemKey, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (missing.Count == 0)
        {
            logger.LogInformation("SystemDashboardSeeder: the system dashboards are present, nothing to insert.");
            return;
        }

        var roles = await db.Roles.AsNoTracking().Select(r => new { r.Id, r.Name }).ToListAsync();

        foreach (var (definition, sortOrder) in missing)
        {
            // A widget for one role, without that role's id, would be shown to everyone: leave the dashboard out.
            var unknownRole = definition.Widgets.Select(w => w.OnlyForRole)
                .FirstOrDefault(name => name is not null && roles.All(r => r.Name != name));
            if (unknownRole is not null)
            {
                logger.LogWarning("SystemDashboardSeeder: '{Dashboard}' not inserted, role '{Role}' does not exist.",
                    definition.Name, unknownRole);
                continue;
            }

            var dashboard = Build(definition, sortOrder, await FreeNameAsync(db, definition.Name),
                role => roles.First(r => r.Name == role).Id);
            db.Dashboards.Add(dashboard);
            try
            {
                await db.SaveChangesAsync();   // one dashboard with everything on it, or nothing
                logger.LogInformation("SystemDashboardSeeder: inserted '{Dashboard}' with {Widgets} widgets.",
                    dashboard.Name, dashboard.Widgets.Count);
            }
            catch (DbUpdateException ex)
            {
                // Another instance starting at the same moment inserted it first (unique SystemKey).
                db.ChangeTracker.Clear();
                if (!await db.Dashboards.IgnoreQueryFilters().AnyAsync(d => d.SystemKey == definition.SystemKey)) throw;
                logger.LogInformation(ex, "SystemDashboardSeeder: '{Dashboard}' was inserted by another instance.", definition.Name);
            }
        }
    }

    /// <summary>The definition's name, or the first free variation when a live dashboard has taken it.</summary>
    private static async Task<string> FreeNameAsync(AppDbContext db, string name)
    {
        for (var n = 1; ; n++)
        {
            var candidate = n == 1 ? name : n == 2 ? $"{name} (standard)" : $"{name} (standard {n - 1})";
            var normalized = DashboardNameRules.Normalize(candidate);
            if (!await db.Dashboards.AnyAsync(d => d.NormalizedName == normalized)) return candidate;
        }
    }

    private static Dashboard Build(SystemDashboardDefinition definition, int sortOrder, string name, Func<string, string> roleId)
    {
        var now = DateTime.UtcNow;
        var dashboard = new Dashboard
        {
            Id = Guid.NewGuid(), Name = name, NormalizedName = DashboardNameRules.Normalize(name),
            Description = definition.Description, IsSystem = true, SystemKey = definition.SystemKey,
            IsActive = true, SortOrder = sortOrder, CreatedAt = now,
        };
        dashboard.Assignments.Add(new DashboardAssignment
        {
            Id = Guid.NewGuid(), DashboardId = dashboard.Id, CreatedAt = now,
            TargetType = DashboardTargetType.Everyone, TargetId = DashboardAudience.EveryoneId,
        });

        var order = 1;
        foreach (var item in definition.Widgets)
        {
            var widget = new DashboardWidget
            {
                Id = Guid.NewGuid(), DashboardId = dashboard.Id, WidgetKey = item.Key, SortOrder = order++,
                ColSpan = item.ColSpan, ConfigJson = "{}", IsVisible = true, CreatedAt = now,
            };
            if (item.OnlyForRole is { } role)
                widget.Audience.Add(new DashboardWidgetAudience
                {
                    Id = Guid.NewGuid(), DashboardWidgetId = widget.Id, CreatedAt = now,
                    TargetType = DashboardTargetType.Role, TargetId = roleId(role),
                });
            dashboard.Widgets.Add(widget);
        }
        return dashboard;
    }
}
