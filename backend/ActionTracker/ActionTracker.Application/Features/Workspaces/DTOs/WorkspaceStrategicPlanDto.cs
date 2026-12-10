using System.ComponentModel.DataAnnotations;

namespace ActionTracker.Application.Features.Workspaces.DTOs;

/// <summary>
/// WO-2026-15 ST-1: one strategic plan linked to a workspace — the items of
/// <c>GET /api/workspaces/{id}/strategies</c> and of <see cref="WorkspaceResponseDto.StrategicPlans"/>.
/// </summary>
public class WorkspaceStrategicPlanDto
{
    public Guid StrategicPlanId { get; set; }

    public string Name { get; set; } = string.Empty;

    public Guid OrgUnitId { get; set; }

    public string OrgUnitName { get; set; } = string.Empty;

    public int StartYear { get; set; }

    public int EndYear { get; set; }

    /// <summary>The plan's status, the C# name as in <see cref="StrategicPlanDropdownItemDto.Status"/>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Status Archived (Q14): its objectives are not offered, a new link is refused.</summary>
    public bool IsArchived { get; set; }

    public DateTime LinkedAt { get; set; }

    /// <summary>Live projects of this workspace whose strategic objective belongs to this plan.</summary>
    public int ProjectCount { get; set; }
}

/// <summary>WO-2026-15 ST-1: payload for <c>PUT /api/workspaces/{id}/strategies</c> — the full list.</summary>
public class SetWorkspaceStrategiesDto
{
    /// <summary>The plans the workspace is linked to after the save; an empty list removes every link.</summary>
    [Required]
    public List<Guid>? StrategicPlanIds { get; set; }
}
