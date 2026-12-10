using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-6: where the W-1 … W-5 widgets are placed — on the five executive system dashboards (assigned to the
/// VP role, AM-5) and on no standard dashboard (D-3 / D-5, assigned to everyone), so nobody else's tabs gain them.
/// </summary>
public static class ExecutiveDashboardPlacement
{
    public static readonly string[] ExecKeys =
    [
        SystemDashboards.ExecOverview, SystemDashboards.ExecDepartment, SystemDashboards.ExecProject,
        SystemDashboards.ExecActions, SystemDashboards.ExecRoadmap,
    ];

    public static async Task ShouldBeOnlyOnTheExecutiveDashboardsAsync(AppDbContext db, IReadOnlyCollection<string> keys)
    {
        // The definitions: every key on an executive dashboard, none on a standard one.
        SystemDashboards.All.Where(d => d.ForRole is null).SelectMany(d => d.Widgets).Select(w => w.Key)
            .Should().NotIntersectWith(keys, "a standard dashboard reaches everyone");
        SystemDashboards.All.Where(d => d.ForRole == AppRoles.VP).SelectMany(d => d.Widgets).Select(w => w.Key)
            .Should().Contain(keys, "W-6 places every one of them");

        // What the start seeded: on system dashboards only the executive ones hold them, each assigned to the VP role only.
        var vp = await db.Roles.AsNoTracking().Where(r => r.Name == AppRoles.VP).Select(r => r.Id).SingleAsync();
        var holders = await db.DashboardWidgets.AsNoTracking()
            .Where(w => keys.Contains(w.WidgetKey) && w.Dashboard.IsSystem)
            .Select(w => w.Dashboard.SystemKey!).Distinct().ToListAsync();
        holders.Should().NotBeEmpty().And.OnlyContain(k => ExecKeys.Contains(k));
        var assignments = await db.DashboardAssignments.AsNoTracking()
            .Where(a => a.Dashboard.SystemKey != null && holders.Contains(a.Dashboard.SystemKey))
            .Select(a => new { a.TargetType, a.TargetId }).ToListAsync();
        assignments.Should().HaveCount(holders.Count)
            .And.OnlyContain(a => a.TargetType == DashboardTargetType.Role && a.TargetId == vp);
    }
}
