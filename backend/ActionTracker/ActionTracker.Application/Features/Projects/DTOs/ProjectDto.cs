using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Common.Extensions;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Projects.DTOs;

public class ProjectResponseDto
{
    public Guid Id { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public Guid WorkspaceId { get; set; }
    public string WorkspaceTitle { get; set; } = string.Empty;

    /// <summary>Global classification (Operational / Strategic), shown as "Classification (global)".</summary>
    public ProjectType ProjectType { get; set; }
    public ProjectStatus Status { get; set; }
    public ActionPriority Priority { get; set; }

    /// <summary>
    /// Internal classification of the project's workspace (WO-2026-11 P-1), or
    /// null. Only ever a classification of the project's own workspace.
    /// </summary>
    public Guid? InternalClassificationId { get; set; }
    public string? InternalClassificationName { get; set; }

    /// <summary>False when the project keeps a classification that has since been deactivated.</summary>
    public bool? InternalClassificationIsActive { get; set; }

    public Guid? StrategicObjectiveId { get; set; }
    public string? StrategicObjectiveStatement { get; set; }

    /// <summary>WO-2026-15 ST-1: the plan (strategy) of the project's objective — null when there is
    /// none or it is not shown (soft-deleted).</summary>
    public Guid? StrategicObjectivePlanId { get; set; }
    public string? StrategicObjectivePlanName { get; set; }
    /// <summary>WO-2026-15 ST-1: the objective's plan is Archived ("archived strategy"): kept on the
    /// project while unchanged, never newly chosen. Null when there is no plan.</summary>
    public bool? StrategicObjectivePlanArchived { get; set; }

    public string ProjectManagerUserId { get; set; } = string.Empty;
    public string ProjectManagerName { get; set; } = string.Empty;

    public List<SponsorDto> Sponsors { get; set; } = new();

    public Guid? OwnerOrgUnitId { get; set; }
    public string? OwnerOrgUnitName { get; set; }

    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }
    public DateTime? ActualStartDate { get; set; }

    /// <summary>2026-12-08: set when the project moved to Completed (or typed since); null otherwise.</summary>
    public DateTime? ActualEndDate { get; set; }

    public decimal? ApprovedBudget { get; set; }
    public string Currency { get; set; } = "AED";
    public bool IsBaselined { get; set; }
    public bool IsDeleted { get; set; }

    // ── Baseline (WO-2026-11 P-4b, AM-6 rules 1 and 7) ──────────────────────
    /// <summary>Planned start when the project was approved (operational: submitted); null before.</summary>
    public DateTime? BaselinePlannedStartDate { get; set; }

    /// <summary>Planned end at the baseline; null before.</summary>
    public DateTime? BaselinePlannedEndDate { get; set; }

    /// <summary>The project has a baseline (approved, or an operational project submitted).</summary>
    public bool HasBaseline => BaselinePlannedEndDate != null;

    /// <summary>Planned start − baseline start, calendar days (positive = later). Null without a baseline.</summary>
    public int? PlannedStartBaselineVarianceDays => ProjectBaseline.VarianceDays(PlannedStartDate, BaselinePlannedStartDate);

    /// <summary>Planned end − baseline end, calendar days (positive = late). Null without a baseline.</summary>
    public int? PlannedEndBaselineVarianceDays => ProjectBaseline.VarianceDays(PlannedEndDate, BaselinePlannedEndDate);

    public int ActionItemCount { get; set; }

    /// <summary>
    /// WO-2026-15 PC-1: <b>Completion</b> — the share of the planned window that has passed, in working days of the
    /// project's workspace calendar, 0–100, one decimal (<c>ProjectRules.TimeCompletion</c>). It measures time, not
    /// work: screens show it beside "Actions done" (the project stats' <c>completionRate</c>, unchanged).
    /// </summary>
    public decimal TimeCompletion { get; set; }

    /// <summary>
    /// WO-2026-11 P-2: the caller's roles on this project — <c>leadProjectManager</c>,
    /// <c>projectManager</c>, <c>sponsor</c>, <c>viewer</c>, <c>teamMember</c>.
    /// </summary>
    public List<string> MyRoles { get; set; } = new();

    /// <summary>P-2: the caller may change the project, its people, milestones and risks.</summary>
    public bool CanManage { get; set; }

    /// <summary>P-2: the caller sees the project's workspace itself (false = only through a project role).</summary>
    public bool CanOpenWorkspace { get; set; }

    /// <summary>
    /// WO-2026-16 SW-2b: <c>false</c> when the caller does not have the workspace in their workspace list — show it
    /// as text and never call a <c>/workspaces/{id}/…</c> route. Left out for everyone else.
    /// </summary>
    public bool? InWorkspaceList { get; set; }

    /// <summary>
    /// WO-2026-11 P-4 (AM-3): the caller may add, change and remove the project's milestones
    /// and action items now — <see cref="CanManage"/> on a Draft, Active or On Hold project.
    /// </summary>
    public bool CanManageItems { get; set; }

    /// <summary>
    /// P-4: for a caller with <see cref="CanManage"/> on a Pending Approval, Completed or
    /// Cancelled project, why milestones and action items cannot be changed; null otherwise.
    /// </summary>
    public string? ItemsLockedReason { get; set; }

    /// <summary>
    /// P-4, per caller since P-4b (AM-6): this caller cannot change the planned dates of the
    /// project or of its milestones — true unless they manage it and it is Draft, Active or On
    /// Hold (<c>ProjectAccess.CanChangePlannedDates</c>). Items have their own flag.
    /// </summary>
    public bool PlannedDatesFrozen { get; set; }

    /// <summary>
    /// P-2b (B5): the caller may press Submit for Approval: a PM of the project or the
    /// Admin role. Whether the project is ready (Draft, milestones, approvers) is
    /// checked by validate-submit and the submit itself.
    /// </summary>
    public bool CanSubmit { get; set; }

    /// <summary>
    /// P-2b (fix 1): the statuses a plain edit (PUT) may set from the current one,
    /// the current one included (<c>ProjectStatusRules</c>).
    /// </summary>
    public List<ProjectStatus> AllowedStatuses { get; set; } = new();

    // ── Status updates (WO-2026-12 F-2) ─────────────────────────────────────
    /// <summary>When the project's last status update was submitted; null when there is none yet.</summary>
    public DateTime? LastStatusUpdateAt { get; set; }

    /// <summary>Whole days since <see cref="LastStatusUpdateAt"/>; null when there is none yet.</summary>
    public int? DaysSinceStatusUpdate { get; set; }

    /// <summary>
    /// Active or On Hold, and the last submitted update — with none yet, the actual start, else the
    /// creation — lies more than <c>Portfolio:StaleAfterDays</c> (14) days back (<c>StatusUpdateRules.IsStale</c>).
    /// </summary>
    public bool IsStale { get; set; }

    /// <summary>The caller may press "Request status update" (<c>ProjectAccess.CanRequestStatusUpdate</c>).</summary>
    public bool CanRequestStatusUpdate { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Human-readable labels
    public string ProjectTypeLabel => ProjectType.GetDescription();
    public string StatusLabel      => Status.GetDescription();
    public string PriorityLabel    => Priority.GetDescription();

    /// <summary>
    /// WO-2026-14 MM-5: the project's live meetings the caller sees (through the meeting's own query filter) —
    /// only on <c>GET /api/projects/{id}</c>, so the project page knows whether to offer the Meetings view without
    /// reading the meeting list. Left out (null) on every other answer: the lists and the POST / PUT answers. Kept
    /// last, so every other field of the answer is written exactly as before.
    /// </summary>
    public int? MeetingCount { get; set; }
}

public class SponsorDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

public class ProjectCreateDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid WorkspaceId { get; set; }
    public ProjectType ProjectType { get; set; }

    /// <summary>Optional internal classification (WO-2026-11 P-1): an active one of <see cref="WorkspaceId"/>, else 400.</summary>
    public Guid? InternalClassificationId { get; set; }

    public Guid? StrategicObjectiveId { get; set; }
    public ActionPriority Priority { get; set; }
    public string ProjectManagerUserId { get; set; } = string.Empty;
    public List<string> SponsorUserIds { get; set; } = new();

    /// <summary>WO-2026-11 P-2: additional project managers (on the workspace's PM list).</summary>
    public List<string>? AdditionalManagerUserIds { get; set; }
    /// <summary>WO-2026-11 P-2: viewers (any active user).</summary>
    public List<string>? ViewerUserIds { get; set; }
    /// <summary>WO-2026-11 P-2: team members (any active user).</summary>
    public List<string>? TeamMemberUserIds { get; set; }

    public Guid? OwnerOrgUnitId { get; set; }
    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }
    public decimal? ApprovedBudget { get; set; }
}

public class ProjectUpdateDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ProjectType ProjectType { get; set; }

    /// <summary>
    /// Internal classification (WO-2026-11 P-1). A value sets it (an active one
    /// of the project's workspace; the one the project already has is accepted
    /// even when inactive); null or missing keeps the current one, so screens
    /// that do not send it never clear it.
    /// </summary>
    public Guid? InternalClassificationId { get; set; }

    /// <summary>True removes the internal classification. Not together with <see cref="InternalClassificationId"/>.</summary>
    public bool ClearInternalClassification { get; set; }

    public ProjectStatus Status { get; set; }
    public Guid? StrategicObjectiveId { get; set; }
    public ActionPriority Priority { get; set; }
    public string ProjectManagerUserId { get; set; } = string.Empty;
    public List<string> SponsorUserIds { get; set; } = new();

    /// <summary>WO-2026-11 P-2: additional project managers. Missing (null) keeps them.</summary>
    public List<string>? AdditionalManagerUserIds { get; set; }
    /// <summary>WO-2026-11 P-2: viewers. Missing (null) keeps them.</summary>
    public List<string>? ViewerUserIds { get; set; }
    /// <summary>WO-2026-11 P-2: team members. Missing (null) keeps them.</summary>
    public List<string>? TeamMemberUserIds { get; set; }

    /// <summary>
    /// The owning org unit (WO-2026-12 F-6: a project's department on the executive dashboards, AM-1). A value sets
    /// it (a live org unit; the one the project already has is accepted even if deleted since); <b>null or missing
    /// keeps the current one</b>, so screens that do not send it never clear it.
    /// </summary>
    public Guid? OwnerOrgUnitId { get; set; }

    /// <summary>True removes the owning org unit. Not together with <see cref="OwnerOrgUnitId"/>.</summary>
    public bool ClearOwnerOrgUnit { get; set; }

    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }
    public DateTime? ActualStartDate { get; set; }

    /// <summary>
    /// 2026-12-08: the actual end. <b>Missing (null) keeps the stored value</b> — the screens that
    /// do not show it never send it. Accepted only when the project is (or becomes) Completed;
    /// not after today in the workspace calendar's time zone, not before the actual start.
    /// Moving to Completed without it sets today. See <c>ProjectActualDates</c>.
    /// </summary>
    public DateTime? ActualEndDate { get; set; }

    public decimal? ApprovedBudget { get; set; }

    /// <summary>
    /// WO-2026-11 P-4b: reason stored with the schedule change when this save changes the
    /// planned dates of a project that has a baseline (at most 1000 characters). Required
    /// when the planned end moves later (D3).
    /// </summary>
    public string? ScheduleChangeReason { get; set; }
}

public class StrategicObjectiveOptionDto
{
    public Guid Id { get; set; }
    public string ObjectiveCode { get; set; } = string.Empty;
    public string Statement { get; set; } = string.Empty;

    /// <summary>WO-2026-15 ST-1: the objective's plan, so a form can group the objectives of several plans.</summary>
    public Guid StrategicPlanId { get; set; }
    public string StrategicPlanName { get; set; } = string.Empty;
}

public class ProjectStatsDto
{
    public int MilestoneCount       { get; set; }
    public int ActionItemCount      { get; set; }

    /// <summary>
    /// 0–100 %: the share of the project's live action items that are Done. Kept with its name and value for
    /// older clients and the exports; the project page's "Actions done" shows <see cref="Progress"/> since
    /// WO-2026-15 PC-1 step 2 (owner, 2026-12-09).
    /// </summary>
    public decimal CompletionRate   { get; set; }

    /// <summary>
    /// "Actions done" (WO-2026-15 PC-1, owner 2026-12-09): <c>ProjectRules.Progress</c> — the figure the dashboards
    /// show for the same project (Completed = 100; no action items = the mean completion of its live, not Cancelled
    /// milestones). Never compared with Completion (<c>timeCompletion</c>).
    /// </summary>
    public decimal Progress         { get; set; }

    public decimal OnTimeRate       { get; set; }  // 0-100 %
    public int EscalatedCount       { get; set; }
}

public class ProjectFilterDto
{
    public Guid? WorkspaceId { get; set; }
    public ProjectStatus? Status { get; set; }
    public ProjectType? ProjectType { get; set; }
    public ActionPriority? Priority { get; set; }

    /// <summary>Only projects with this internal classification (by id — WO-2026-11 P-1).</summary>
    public Guid? InternalClassificationId { get; set; }

    /// <summary>True = only projects without an internal classification.</summary>
    public bool Unclassified { get; set; }

    public string? SearchTerm { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string SortBy { get; set; } = "createdAt";
    public bool SortDescending { get; set; } = true;
    public bool IncludeDeleted { get; set; } = false;

    /// <summary>
    /// When non-null and non-empty, only projects whose OwnerOrgUnitId is in this
    /// list (or is null) are returned. Populated server-side from the user's
    /// org unit scope — never sent from the client.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<Guid>? VisibleOrgUnitIds { get; set; }

    /// <summary>
    /// When non-null, only projects belonging to one of these workspace IDs are
    /// returned. Populated server-side from <c>IWorkspaceAccessResolver</c>; a
    /// <c>null</c> value means "no workspace restriction" (privileged role).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<Guid>? VisibleWorkspaceIds { get; set; }

    /// <summary>
    /// WO-2026-11 P-2: projects where the caller is lead PM, sponsor or a project
    /// member — listed even outside <see cref="VisibleWorkspaceIds"/>. Always set by
    /// the controller from <c>IWorkspaceAccessResolver</c> (a query-string value is
    /// overwritten).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<Guid> RoleProjectIds { get; set; } = new();

    /// <summary>WO-2026-11 P-2 (My Projects): only projects where the caller holds a project role.</summary>
    public bool Mine { get; set; }

    /// <summary>
    /// When non-null and non-empty, only projects whose StrategicObjectiveId is
    /// in this list are returned. Used by the strategy page to fetch projects
    /// linked to the objectives of the currently-viewed strategic plan.
    /// </summary>
    public List<Guid>? StrategicObjectiveIds { get; set; }
}
