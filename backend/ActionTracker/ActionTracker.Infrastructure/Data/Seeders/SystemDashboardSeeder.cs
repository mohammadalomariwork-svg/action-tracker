using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Infrastructure.Data.Seeders;

/// <summary>
/// Inserts the standard dashboards (<see cref="SystemDashboards"/>, WO-2026-11 D-3) that are missing,
/// each with its widgets and one assignment — to everyone, or (WO-2026-12 W-6, AM-5) to the one role its
/// definition names — and, since W-6, its dashboard context (F-8) with the drill targets wired to the
/// system dashboards they name. Insert-only and idempotent: a dashboard is found by its
/// <see cref="Dashboard.SystemKey"/> in any state, and an existing one is never changed — so an assignment
/// an administrator removed stays removed, and a target is only ever written on a dashboard inserted in
/// the same run.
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
        var inserted = new List<(Dashboard Dashboard, SystemDashboardDefinition Definition)>();
        var takenNames = new HashSet<string>(StringComparer.Ordinal);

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

            // WO-2026-12 W-6: a dashboard for one role, without that role, would reach nobody — a later start inserts it.
            if (definition.ForRole is { } forRole && roles.All(r => r.Name != forRole))
            {
                logger.LogWarning("SystemDashboardSeeder: '{Dashboard}' not inserted, role '{Role}' does not exist.",
                    definition.Name, forRole);
                continue;
            }

            var name = await FreeNameAsync(db, definition.Name, takenNames);
            takenNames.Add(DashboardNameRules.Normalize(name));
            var dashboard = Build(definition, sortOrder, name, role => roles.First(r => r.Name == role).Id);
            db.Dashboards.Add(dashboard);
            inserted.Add((dashboard, definition));
        }
        if (inserted.Count == 0) return;

        // Everything inserted in this run, and the drill targets between them, or nothing: the targets need the rows
        // first (they point at one another), and a system dashboard's context cannot be changed later (409).
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync() : null;
        try
        {
            await db.SaveChangesAsync();
            if (await WireTargetsAsync(db, inserted)) await db.SaveChangesAsync();
            if (transaction is not null) await transaction.CommitAsync();
        }
        catch (DbUpdateException ex)
        {
            // Another instance starting at the same moment inserted them first (unique SystemKey).
            if (transaction is not null) await transaction.RollbackAsync();
            db.ChangeTracker.Clear();
            var keys = inserted.Select(x => x.Definition.SystemKey).ToList();
            var present = await db.Dashboards.IgnoreQueryFilters().CountAsync(d => d.SystemKey != null && keys.Contains(d.SystemKey));
            if (present < keys.Count) throw;
            logger.LogInformation(ex, "SystemDashboardSeeder: {Dashboards} were inserted by another instance.", string.Join(", ", keys));
            return;
        }

        foreach (var (dashboard, _) in inserted)
            logger.LogInformation("SystemDashboardSeeder: inserted '{Dashboard}' with {Widgets} widgets.",
                dashboard.Name, dashboard.Widgets.Count);
    }

    /// <summary>
    /// WO-2026-12 W-6: sets the drill targets of the dashboards inserted in this run to the live system dashboards their
    /// definitions name (a dashboard may name itself). A target that is missing or deleted stays empty — the drill then
    /// falls back as F-8 says. Dashboards that were already there are never touched. True when anything was set.
    /// </summary>
    private static async Task<bool> WireTargetsAsync(
        AppDbContext db, IReadOnlyList<(Dashboard Dashboard, SystemDashboardDefinition Definition)> inserted)
    {
        var keys = inserted.SelectMany(x => x.Definition.Context.TargetKeys()).Distinct().ToList();
        if (keys.Count == 0) return false;
        var ids = await db.Dashboards.AsNoTracking()   // live only (query filter)
            .Where(d => d.SystemKey != null && keys.Contains(d.SystemKey))
            .Select(d => new { d.Id, Key = d.SystemKey! })
            .ToListAsync();
        Guid? IdOf(string? key) => key is null ? null : ids.FirstOrDefault(x => x.Key == key)?.Id;

        var changed = false;
        foreach (var (dashboard, definition) in inserted)
        {
            var context = definition.Context;
            dashboard.DepartmentDashboardId = IdOf(context.DepartmentTarget);
            dashboard.ProjectDashboardId = IdOf(context.ProjectTarget);
            dashboard.TrackerDashboardId = IdOf(context.TrackerTarget);
            dashboard.RoadmapDashboardId = IdOf(context.RoadmapTarget);
            changed |= dashboard.DepartmentDashboardId is not null || dashboard.ProjectDashboardId is not null
                    || dashboard.TrackerDashboardId is not null || dashboard.RoadmapDashboardId is not null;
        }
        return changed;
    }

    /// <summary>
    /// The definition's name, or the first free variation when a live dashboard — or one inserted earlier in the same
    /// run (<paramref name="taken"/>, normalized) — has taken it.
    /// </summary>
    private static async Task<string> FreeNameAsync(AppDbContext db, string name, IReadOnlySet<string> taken)
    {
        for (var n = 1; ; n++)
        {
            var candidate = n == 1 ? name : n == 2 ? $"{name} (standard)" : $"{name} (standard {n - 1})";
            var normalized = DashboardNameRules.Normalize(candidate);
            if (!taken.Contains(normalized) && !await db.Dashboards.AnyAsync(d => d.NormalizedName == normalized)) return candidate;
        }
    }

    private static Dashboard Build(SystemDashboardDefinition definition, int sortOrder, string name, Func<string, string> roleId)
    {
        var now = DateTime.UtcNow;
        var context = definition.Context;
        var dashboard = new Dashboard
        {
            Id = Guid.NewGuid(), Name = name, NormalizedName = DashboardNameRules.Normalize(name),
            Description = definition.Description, IsSystem = true, SystemKey = definition.SystemKey,
            IsActive = true, SortOrder = sortOrder, CreatedAt = now,
            // WO-2026-12 W-6: the F-8 context (the targets are wired once every row exists).
            FilterDepartments = context.Departments, FilterProjectType = context.ProjectType,
            FilterRag = context.Rag, FilterPeriod = context.Period,
            RequiredParameter = context.Requires, PrintPaperSize = context.Paper,
        };
        dashboard.Assignments.Add(definition.ForRole is { } forRole
            ? new DashboardAssignment
            {
                Id = Guid.NewGuid(), DashboardId = dashboard.Id, CreatedAt = now,
                TargetType = DashboardTargetType.Role, TargetId = roleId(forRole),
            }
            : new DashboardAssignment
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
