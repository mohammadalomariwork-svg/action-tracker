using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ActionItems;

/// <summary>
/// WO-2026-11 P-4 (rule 3, D1): what a PUT on an item of a closed project (Pending
/// Approval, Completed, Cancelled) may still do. Compares the payload with the stored
/// item, so the edit drawers — which send every field on each save — count only what
/// actually changes:
/// (a) the actual dates may change in every status (A-1 — recorded facts);
/// (b) on a Cancelled project an open item may be closed (status → Done, Cancelled or
///     Deferred, with its progress), nothing else.
/// </summary>
public static class ActionItemEditScope
{
    public static bool AllowedOnClosedProject(
        ActionItem item, IReadOnlyCollection<string> currentAssigneeIds, ActionItemUpdateDto dto, ProjectStatus projectStatus)
    {
        var statusChanges = dto.Status is { } s && s != item.Status;
        var closing = statusChanges && ProjectContentRules.AllowsClosing(projectStatus, item.Status, dto.Status!.Value);
        var progressChanges = dto.Progress is { } p && p != item.Progress;

        return !ChangesBeyondStatus(item, currentAssigneeIds, dto)
               && (!statusChanges || closing)
               && (!progressChanges || closing);
    }

    /// <summary>True when the payload changes anything but the status, the progress and the actual dates.</summary>
    public static bool ChangesBeyondStatus(ActionItem item, IReadOnlyCollection<string> currentAssigneeIds, ActionItemUpdateDto dto) =>
        (dto.Title is not null && dto.Title.Trim() != (item.Title ?? string.Empty).Trim())
        || (dto.Description is not null && Normalize(dto.Description) != Normalize(item.Description))
        || (dto.WorkspaceId is { } ws && ws != item.WorkspaceId)
        || (dto.ProjectId is { } pid && (pid == Guid.Empty ? item.ProjectId != null : pid != item.ProjectId))
        || (dto.MilestoneId is { } mid && (mid == Guid.Empty ? item.MilestoneId != null : mid != item.MilestoneId))
        || (dto.AssigneeIds is not null && !SameUsers(dto.AssigneeIds, currentAssigneeIds))
        || (dto.Priority is { } pr && pr != item.Priority)
        || (dto.StartDate is { } start && (item.StartDate is null || start.Date != item.StartDate.Value.Date))
        || (dto.DueDate is { } due && due.Date != item.DueDate.Date)
        || (dto.IsEscalated is { } esc && esc != item.IsEscalated)
        || (dto.IsEscalated == true && !string.IsNullOrWhiteSpace(dto.EscalationExplanation))
        || dto.Tags is not null
        || ActionItemSourceRules.Changes(item, dto);   // WO-2026-12 F-5: like any other field

    private static string Normalize(string? value) => (value ?? string.Empty).Trim();

    private static bool SameUsers(IEnumerable<string> a, IEnumerable<string> b) =>
        a.Select(x => x.ToUpperInvariant()).ToHashSet().SetEquals(b.Select(x => x.ToUpperInvariant()));
}
