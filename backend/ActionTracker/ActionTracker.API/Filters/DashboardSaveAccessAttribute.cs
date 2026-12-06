using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Permissions.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ActionTracker.API.Filters;

/// <summary>
/// WO-2026-11 D-4. The builder's save (<c>PUT /api/admin/dashboards/{id}/definition</c>) changes details,
/// layout and links (DashboardManagement.Edit) and audiences (DashboardManagement.Assign) in one request, so its
/// route policy is DashboardManagement.View and the service decides per change. A caller who holds neither Edit
/// nor Assign can save nothing: this filter answers them 403 with the reason before model validation, so the
/// answer does not depend on the body. The check is the one the policies make (<see cref="IEffectivePermissionService"/>).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class DashboardSaveAccessAttribute : TypeFilterAttribute
{
    public const string Reason =
        "Saving a dashboard needs the DashboardManagement.Edit or DashboardManagement.Assign permission.";

    public DashboardSaveAccessAttribute() : base(typeof(DashboardSaveAccessFilter))
    {
        // Before the [ApiController] model-state filter (-2000).
        Order = int.MinValue + 1;
    }
}

/// <summary>The filter behind <see cref="DashboardSaveAccessAttribute"/>.</summary>
public sealed class DashboardSaveAccessFilter : IAsyncActionFilter
{
    private readonly IEffectivePermissionService _permissions;

    public DashboardSaveAccessFilter(IEffectivePermissionService permissions) => _permissions = permissions;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var userId = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        if (!await _permissions.HasPermissionAsync(userId, "DashboardManagement", "Edit")
            && !await _permissions.HasPermissionAsync(userId, "DashboardManagement", "Assign"))
        {
            context.Result = new ObjectResult(ApiResponse<object>.Fail(DashboardSaveAccessAttribute.Reason))
            {
                StatusCode = StatusCodes.Status403Forbidden,
            };
            return;
        }
        await next();
    }
}
