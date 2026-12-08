using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;

namespace ActionTracker.Application.Features.ActionItems.Mappers;

public static class ActionItemMapper
{
    public static ActionItemResponseDto ToDto(ActionItem item) => new()
    {
        Id             = item.Id,
        ActionId       = item.ActionId,
        Title          = item.Title,
        Description    = item.Description,
        WorkspaceId    = item.WorkspaceId,
        WorkspaceTitle = item.Workspace?.Title ?? string.Empty,
        ProjectId      = item.ProjectId,
        ProjectName    = item.Project?.Name,
        MilestoneId    = item.MilestoneId,
        MilestoneName  = item.Milestone?.Name,
        IsStandalone   = item.IsStandalone,
        Priority       = item.Priority,
        Status         = item.Status,
        StartDate      = item.StartDate,
        DueDate        = item.DueDate,
        ActualStartDate = item.ActualStartDate,
        ActualEndDate   = item.ActualEndDate,
        // WO-2026-11 P-4b — the project is loaded with every item the mapper sees.
        BaselineStartDate = item.BaselineStartDate,
        BaselineDueDate   = item.BaselineDueDate,
        AddedAfterBaseline = item.ProjectId != null && item.Project?.BaselinePlannedEndDate != null
                             && item.BaselineDueDate == null,
        PlannedStartBaselineVarianceDays = ProjectBaseline.VarianceDays(item.StartDate, item.BaselineStartDate),
        PlannedEndBaselineVarianceDays   = ProjectBaseline.VarianceDays(item.DueDate, item.BaselineDueDate),
        ActualEndBaselineVarianceDays    = ProjectBaseline.VarianceDays(item.ActualEndDate, item.BaselineDueDate),
        Progress       = item.Progress,
        IsEscalated    = item.IsEscalated,
        Source          = item.Source,            // WO-2026-12 F-5
        SourceReference = item.SourceReference,
        SourceDate      = item.SourceDate,
        CreatedAt      = item.CreatedAt,
        UpdatedAt      = item.UpdatedAt,
        IsDeleted      = item.IsDeleted,
        Assignees      = item.Assignees?.Select(a => new AssigneeDto
        {
            UserId   = a.UserId,
            FullName = a.User?.FullName ?? string.Empty,
            Email    = a.User?.Email    ?? string.Empty,
        }).ToList() ?? new(),
        Escalations    = item.Escalations?.OrderByDescending(e => e.CreatedAt).Select(e => new EscalationDto
        {
            Id              = e.Id,
            Explanation     = e.Explanation,
            EscalatedByUserId = e.EscalatedByUserId,
            EscalatedByName = e.EscalatedByUser?.FullName ?? string.Empty,
            CreatedAt       = e.CreatedAt,
        }).ToList() ?? new(),
    };
}
