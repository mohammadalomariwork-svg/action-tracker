using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Tags.DTOs;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ActionItems.DTOs;

public class ActionItemResponseDto
{
    public Guid Id { get; set; }
    public string ActionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public Guid WorkspaceId { get; set; }
    public string WorkspaceTitle { get; set; } = string.Empty;

    public Guid? ProjectId { get; set; }
    public string? ProjectName { get; set; }

    public Guid? MilestoneId { get; set; }
    public string? MilestoneName { get; set; }

    public bool IsStandalone { get; set; }

    public ActionPriority Priority { get; set; }
    public ActionStatus Status { get; set; }

    /// <summary>Planned start.</summary>
    public DateTime? StartDate { get; set; }

    /// <summary>Planned end.</summary>
    public DateTime DueDate { get; set; }

    /// <summary>Actual start (WO-2026-11 A-1).</summary>
    public DateTime? ActualStartDate { get; set; }

    /// <summary>Actual end (WO-2026-11 A-1); set only while the item is Done.</summary>
    public DateTime? ActualEndDate { get; set; }

    /// <summary>
    /// Actual end minus planned end, in calendar days: positive = late,
    /// 0 = on time, negative = early. Null when there is no actual end.
    /// </summary>
    public int? ActualEndVarianceDays =>
        ActualEndDate.HasValue ? (int)(ActualEndDate.Value.Date - DueDate.Date).TotalDays : null;

    // ── Baseline (WO-2026-11 P-4b, AM-6 rules 1 and 7) ──────────────────────
    /// <summary>Planned start when the project got its baseline; null without one.</summary>
    public DateTime? BaselineStartDate { get; set; }

    /// <summary>Planned end when the project got its baseline; null without one.</summary>
    public DateTime? BaselineDueDate { get; set; }

    /// <summary>A project item without a baseline in a project that has one: "added after approval".</summary>
    public bool AddedAfterBaseline { get; set; }

    /// <summary>Planned start − baseline start, calendar days (positive = later). Null without both.</summary>
    public int? PlannedStartBaselineVarianceDays { get; set; }

    /// <summary>Planned end − baseline end, calendar days (positive = late). Null without a baseline.</summary>
    public int? PlannedEndBaselineVarianceDays { get; set; }

    /// <summary>Actual end − baseline end, calendar days (positive = late). Null without both.</summary>
    public int? ActualEndBaselineVarianceDays { get; set; }

    public int Progress { get; set; }
    public bool IsEscalated { get; set; }

    // ── Source (WO-2026-12 F-5) ──────────────────────────────────────────────
    /// <summary>Where the item came from; Manual for every item that existed before F-5.</summary>
    public ActionSource Source { get; set; }

    /// <summary>A short reference to the source, e.g. "MoM 03-Nov"; null when none.</summary>
    public string? SourceReference { get; set; }

    /// <summary>The day of the meeting or e-mail; null when none.</summary>
    public DateTime? SourceDate { get; set; }

    // ── Sub-items (WO-2026-11 A-2) — shown as "x of y done"; never counted as action items ──

    /// <summary>Live sub-items of this item.</summary>
    public int SubItemCount { get; set; }

    /// <summary>Live sub-items marked done.</summary>
    public int SubItemDoneCount { get; set; }

    /// <summary>
    /// How many of the sub-items the caller is assigned to. Filled only by
    /// <c>GET /api/action-items/assigned-via-sub-items</c>; null elsewhere.
    /// </summary>
    public int? MySubItemCount { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }

    /// <summary>Tags (WO-2026-11 A-5), by name; all of the item's own workspace. Empty while the tag tables are missing.</summary>
    public List<TagDto> Tags { get; set; } = new();

    /// <summary>
    /// WO-2026-11 P-2 / P-2b: the caller may work on this item (edit, status, requests,
    /// escalation, updates, files, sub-items): its creator and assignees, whoever manages
    /// its project; a standalone item also the workspace's admins and an Admin.
    /// </summary>
    public bool CanWork { get; set; }

    /// <summary>
    /// WO-2026-11 P-2b (fix 9): on a live item the delete would succeed, on a deleted one the
    /// restore (permission policies aside). A project item: the manage right on the project,
    /// and (P-4) the project Draft, Active or On Hold; a standalone item: its creator, the
    /// workspace's admins or an Admin.
    /// </summary>
    public bool CanDelete { get; set; }

    /// <summary>
    /// WO-2026-11 P-4: the caller may edit the item (PUT, status): <see cref="CanWork"/> and its
    /// project accepts the change — Draft, Active or On Hold; on a Cancelled project an open item
    /// may only be closed. Sub-items, updates and files follow <see cref="CanWork"/>, and so does
    /// the actual-dates correction on a Done item.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// WO-2026-11 P-4, per caller since P-4b (AM-6): a project item whose planned dates this caller
    /// cannot change with a PUT — Draft: whoever may edit it; Active / On Hold: only the project's
    /// managers; Pending Approval, Completed, Cancelled: nobody. Always false for a standalone item.
    /// </summary>
    public bool PlannedDatesFrozen { get; set; }

    /// <summary>
    /// WO-2026-11 P-4b: a date-change request from this caller would be accepted (they may work on
    /// the item, it is not Done / Deferred / Cancelled, its project is open, none is pending).
    /// </summary>
    public bool CanRequestDateChange { get; set; }

    /// <summary>
    /// WO-2026-11 P-2b (B4): the caller may give direction now (the item is escalated and they
    /// are its creator, a line manager of an assignee or manage it). Only on GET by id; null elsewhere.
    /// </summary>
    public bool? CanGiveDirection { get; set; }

    /// <summary>
    /// WO-2026-11 P-2: the caller reaches this item only through a role on its project — it
    /// cannot be moved, its tags are read-only and the workspace itself cannot be opened.
    /// </summary>
    public bool ViaProjectRole { get; set; }

    /// <summary>
    /// WO-2026-16 SW-2b: <c>false</c> when the caller does not have the workspace in their workspace list — show it
    /// as text and never call a <c>/workspaces/{id}/…</c> route. Left out for everyone else.
    /// </summary>
    public bool? InWorkspaceList { get; set; }

    // Multi-assignee info
    public List<AssigneeDto> Assignees { get; set; } = new();

    // Escalation history
    public List<EscalationDto> Escalations { get; set; } = new();

    // Numeric enum codes for frontend comparisons
    public int StatusCode   => (int)Status;
    public int PriorityCode => (int)Priority;
    public int SourceCode   => (int)Source;      // WO-2026-12 F-5

    // Human-readable enum labels sourced from [Description] attributes
    public string StatusLabel   => Status.GetDescription();
    public string PriorityLabel => Priority.GetDescription();
    public string SourceLabel   => Source.GetDescription();   // WO-2026-12 F-5

    // Deadline helpers. Open and overdue are the dashboards' rules (ActionItemRules in
    // Features/Dashboard/DashboardRules.cs), so a red row, a count and a drill-down agree.
    public int DaysUntilDue => (int)(DueDate.Date - DateTime.UtcNow.Date).TotalDays;

    /// <summary>Still needs work: To Do, In Progress, In Review or Overdue — never Done, Deferred or Cancelled.</summary>
    public bool IsOpen      => ActionItemRules.IsOpen(Status);

    /// <summary>
    /// Open and either flagged Overdue or past its planned end, by date (not on its due day).
    /// A Done, Deferred or Cancelled item is never overdue.
    /// </summary>
    public bool IsOverdue   => ActionItemRules.IsOverdue(Status, DueDate, DateTime.UtcNow.Date);
}

public class EscalationDto
{
    public Guid Id { get; set; }
    public string Explanation { get; set; } = string.Empty;
    public string EscalatedByUserId { get; set; } = string.Empty;
    public string EscalatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class AssigneeDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}
