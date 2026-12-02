using ActionTracker.Domain.Entities;

namespace ActionTracker.Application.Features.Dashboard;

/// <summary>
/// WO-2026-11 D-2: a dashboard widget limited to linked workspaces. Applied <b>after</b>
/// today's scope (the workspace resolver and the project-role projects, inside the
/// private-workspace query filters), so a narrowed figure is always a subset of what the
/// caller sees today. Null everywhere = no link = today's figures exactly.
/// <para>
/// Built only from <c>IDashboardViewerService.GetScopeAsync</c> /
/// <c>GetShownWidgetsAsync</c> on the server: <see cref="WorkspaceIds"/> are the linked
/// workspaces the caller sees, <see cref="ProjectIds"/> the projects they reach only
/// through a project role inside those links. Nothing from a request enters it.
/// </para>
/// </summary>
public sealed class DashboardNarrowing
{
    public DashboardNarrowing(IEnumerable<Guid> workspaceIds, IEnumerable<Guid> projectIds)
    {
        WorkspaceIds = workspaceIds.Distinct().ToList();
        ProjectIds   = projectIds.Distinct().ToList();
    }

    public IReadOnlyList<Guid> WorkspaceIds { get; }
    public IReadOnlyList<Guid> ProjectIds { get; }

    /// <summary>A stable key, so equal narrowings share one computed source.</summary>
    public string Key =>
        string.Join(",", WorkspaceIds.OrderBy(id => id)) + "|" + string.Join(",", ProjectIds.OrderBy(id => id));
}

/// <summary>
/// The dashboards' scope as query filters — the one place both the existing analytics and
/// the D-2 widget sources take it from. <see cref="InDashboardScope(IQueryable{ActionItem}, List{Guid}?, List{Guid})"/>
/// is today's rule (resolver workspaces, null = no restriction, plus project-role projects);
/// <see cref="NarrowedTo(IQueryable{ActionItem}, DashboardNarrowing?)"/> applies a link on top.
/// </summary>
public static class DashboardScopeQueries
{
    public static IQueryable<ActionItem> InDashboardScope(
        this IQueryable<ActionItem> query, List<Guid>? workspaceIds, List<Guid> roleProjectIds) =>
        workspaceIds is null
            ? query
            : query.Where(a => workspaceIds.Contains(a.WorkspaceId)
                || (a.ProjectId != null && roleProjectIds.Contains(a.ProjectId.Value)));

    public static IQueryable<ActionItem> NarrowedTo(this IQueryable<ActionItem> query, DashboardNarrowing? narrowing)
    {
        if (narrowing is null) return query;
        var workspaceIds = narrowing.WorkspaceIds.ToList();
        var projectIds   = narrowing.ProjectIds.ToList();
        return query.Where(a => workspaceIds.Contains(a.WorkspaceId)
            || (a.ProjectId != null && projectIds.Contains(a.ProjectId.Value)));
    }

    public static IQueryable<Project> InDashboardScope(
        this IQueryable<Project> query, List<Guid>? workspaceIds, List<Guid> roleProjectIds) =>
        workspaceIds is null
            ? query
            : query.Where(p => workspaceIds.Contains(p.WorkspaceId) || roleProjectIds.Contains(p.Id));

    public static IQueryable<Project> NarrowedTo(this IQueryable<Project> query, DashboardNarrowing? narrowing)
    {
        if (narrowing is null) return query;
        var workspaceIds = narrowing.WorkspaceIds.ToList();
        var projectIds   = narrowing.ProjectIds.ToList();
        return query.Where(p => workspaceIds.Contains(p.WorkspaceId) || projectIds.Contains(p.Id));
    }
}
