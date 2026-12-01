using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DashboardEntity = ActionTracker.Domain.Entities.Dashboard;

namespace ActionTracker.Tests.Integration;

/// <summary>Shared helpers of the WO-2026-11 D-1 integration tests (seeding straight into the host's database).</summary>
public abstract class DashboardsIntegrationTestBase : TagsIntegrationTestBase
{
    protected DashboardsIntegrationTestBase(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    protected static string Unique() => Guid.NewGuid().ToString("N")[..8];

    protected async Task<System.Net.HttpStatusCode> StatusAsync(HttpMethod method, string url, Session? as_, object? body = null)
        => (await SendAsync(method, url, as_, body)).StatusCode;

    protected async Task<string> RoleIdAsync(string roleName)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Roles.SingleAsync(r => r.Name == roleName)).Id;
    }

    /// <summary>A dashboard written straight to the database — the only way to make a system dashboard before D-3.</summary>
    protected async Task<Guid> SeedDashboardAsync(
        string name, bool system = false, bool active = true,
        (DashboardTargetType Type, string Id)[]? assignments = null, string[]? widgets = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var d = new DashboardEntity
        {
            Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant(), IsSystem = system,
            SystemKey = system ? "test." + Unique() : null, IsActive = active, CreatedAt = DateTime.UtcNow,
        };
        db.Dashboards.Add(d);
        foreach (var (type, id) in assignments ?? [])
            db.DashboardAssignments.Add(new DashboardAssignment { Id = Guid.NewGuid(), DashboardId = d.Id, TargetType = type, TargetId = id });
        var order = 1;
        foreach (var key in widgets ?? [])
            db.DashboardWidgets.Add(new DashboardWidget
            {
                Id = Guid.NewGuid(), DashboardId = d.Id, WidgetKey = key, SortOrder = order++, ColSpan = 1, ConfigJson = "{}",
                CreatedAt = DateTime.UtcNow,
            });
        await db.SaveChangesAsync();
        return d.Id;
    }
}
