using ActionTracker.API.Models;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.API.Filters;

/// <summary>
/// WO-2026-16 SW-2b (before: WO-2026-11 P-2). Keeps a workspace's own data — the routes that take its id — for the
/// people who have the workspace in their workspace list (<see cref="IWorkspaceAccessResolver"/>: the Admin / PMO
/// roles, its admins and members, direct or through the division; a private workspace only its own admins and
/// members). Everyone else gets 404 with the text of an id that does not exist, so the answer says nothing.
/// <list type="bullet">
/// <item>A <b>GET</b> needs the list. The only way round it is <see cref="ProjectManagersListMayReadAttribute"/> on the action.</item>
/// <item>A <b>write</b> needs the workspace-level rule here (404); who may change it is <see cref="WorkspaceSettingsAccessAttribute"/>'s.</item>
/// <item>An id that does not exist is 404 here, on reads and writes alike — the action never runs.</item>
/// </list>
/// Put it on every controller (or action) whose routes carry a workspace id and name the route parameter. Runs
/// before model validation, so the body does not change the answer. <c>WorkspaceRouteAccessTests</c> finds every
/// route with a workspace id by reflection and fails when one is not covered, or lets someone in undeclared.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class WorkspaceLevelAccessAttribute : TypeFilterAttribute
{
    public WorkspaceLevelAccessAttribute(string routeParameter = "workspaceId")
        : base(typeof(WorkspaceLevelAccessFilter))
    {
        RouteParameter = routeParameter;
        Arguments = new object[] { routeParameter };
        // Before the [ApiController] model-state filter (-2000).
        Order = int.MinValue;
    }

    public string RouteParameter { get; }
}

/// <summary>
/// WO-2026-16 SW-2b. Declares the one exception to the workspace list on a GET: people on the Project Managers list of
/// a workspace that is not private may read this route too — they create projects there (P-2b, B2), and the project
/// form needs it. A new exception is a decision for the owner; <c>WorkspaceRouteAccessTests</c> names the routes that have it.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ProjectManagersListMayReadAttribute : Attribute
{
}

/// <summary>The filter behind <see cref="WorkspaceLevelAccessAttribute"/>.</summary>
public sealed class WorkspaceLevelAccessFilter : IAsyncActionFilter
{
    private readonly string _routeParameter;
    private readonly IAppDbContext _db;
    private readonly IWorkspaceAccessResolver _resolver;

    public WorkspaceLevelAccessFilter(string routeParameter, IAppDbContext db, IWorkspaceAccessResolver resolver)
    {
        _routeParameter = routeParameter;
        _db = db;
        _resolver = resolver;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.RouteData.Values.TryGetValue(_routeParameter, out var raw)
            && Guid.TryParse(raw?.ToString(), out var workspaceId)
            && !await MayPassAsync(context, workspaceId))
        {
            context.Result = NotFoundResult(workspaceId);
            return;
        }

        await next();
    }

    /// <summary>The one answer for a workspace the caller does not see and for an id that does not exist.</summary>
    internal static NotFoundObjectResult NotFoundResult(Guid workspaceId)
        => new(ApiResponse<object>.Fail($"Workspace {workspaceId} not found."));

    private async Task<bool> MayPassAsync(ActionExecutingContext context, Guid workspaceId)
    {
        // Missing, or private and not the caller's: nobody gets further, whatever their role.
        if (!await _resolver.IsWorkspaceLevelVisibleAsync(_db.CurrentUserId, workspaceId)) return false;
        if (!HttpMethods.IsGet(context.HttpContext.Request.Method) || _db.CurrentUserId is not { } userId) return true;

        var listed = await _resolver.GetVisibleWorkspaceIdsAsync(userId);
        if (listed is null || listed.Contains(workspaceId)) return true;

        return context.ActionDescriptor.EndpointMetadata.OfType<ProjectManagersListMayReadAttribute>().Any()
            && await _db.WorkspaceProjectManagers.AnyAsync(p => p.WorkspaceId == workspaceId && p.UserId == userId);
    }
}
