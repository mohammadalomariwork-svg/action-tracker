using System.Text.Json;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.DTOs;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-11 D-2 — what each widget's data looks like. A slice of an existing dashboard
// DTO keeps the source's property names, so its JSON is exactly that part of today's
// response (the parity tests compare them by name).

// ── Responses of the widget data routes ──────────────────────────────────────

public class WidgetDataDto
{
    public Guid WidgetId { get; set; }
    public string WidgetKey { get; set; } = string.Empty;

    /// <summary>The stored settings (missing ones take their catalogue default).</summary>
    public JsonElement Settings { get; set; }

    /// <summary>The widget's data; null when the widget has no data provider (every catalogue key has one since D-5).</summary>
    public object? Data { get; set; }

    /// <summary>Why <see cref="Data"/> is null, if it is.</summary>
    public string? Note { get; set; }

    /// <summary>
    /// The widget's data could not be loaded (WO-2026-11 D-3) while the rest of the dashboard could.
    /// The widget's own data route tries again.
    /// </summary>
    public bool Failed { get; set; }
}

public class DashboardDataDto
{
    public Guid DashboardId { get; set; }

    /// <summary>The year the strategy widgets measure (the request's, else the current year).</summary>
    public int Year { get; set; }

    /// <summary>Every widget shown to the caller, in sort order.</summary>
    public List<WidgetDataDto> Widgets { get; set; } = new();

    /// <summary>
    /// The workspaces the dashboard covers for the caller (WO-2026-11 D-3), whatever workspace the
    /// request chose; empty when nothing shown follows a workspace. More than one = a selector is offered.
    /// </summary>
    public List<DashboardWorkspaceOptionDto> Workspaces { get; set; } = new();

    /// <summary>
    /// WO-2026-12 F-8: the dashboard context — only for a dashboard that shows a filter-bar control or requires a
    /// parameter; null (left out of the JSON) for every other dashboard, whose answer is exactly what it was.
    /// </summary>
    public DashboardDataContextDto? Context { get; set; }
}

/// <summary>
/// WO-2026-12 F-8: what the filter bar, the parameter picker and the breadcrumb need, for the caller and the request's
/// values. A department or project that is unknown, hidden from the caller or outside the other values is answered
/// alike: <c>departmentUnavailable</c> / <c>projectUnavailable</c>, nothing counted, never a name or an id.
/// </summary>
public class DashboardDataContextDto
{
    /// <summary>"Data as of": when the figures were computed.</summary>
    public DateTime ComputedAt { get; set; }

    /// <summary>The period as the address carries it (<c>thisQuarter</c> when none was asked for) and its days, both inclusive.</summary>
    public string Period { get; set; } = DashboardContextRules.ThisQuarter;
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }

    /// <summary>The office the context is for (one of <c>PortfolioStates</c>) and the sentence to show when it is not Ready.</summary>
    public string OfficeState { get; set; } = string.Empty;
    public string? OfficeMessage { get; set; }
    public Portfolio.PortfolioOfficeDto? Office { get; set; }

    /// <summary>The department tabs after "All departments": the root's children holding a project the caller sees, then "Other".</summary>
    public List<DashboardDepartmentTabDto> Departments { get; set; } = new();

    /// <summary>The department applied (a tab's key: its id or <c>other</c>) and its name; null when none or unavailable.</summary>
    public string? DepartmentId { get; set; }
    public string? DepartmentName { get; set; }

    /// <summary>True when a department was asked for that is not one of <see cref="Departments"/>; null otherwise.</summary>
    public bool? DepartmentUnavailable { get; set; }

    /// <summary>The project applied, with its code and name; null when none or unavailable.</summary>
    public Guid? ProjectId { get; set; }
    public string? ProjectCode { get; set; }
    public string? ProjectName { get; set; }

    /// <summary>True when a project was asked for that is not among the projects the other values leave; null otherwise.</summary>
    public bool? ProjectUnavailable { get; set; }

    /// <summary>The type and RAG applied (as the request names them: <c>Strategic</c>, <c>Red</c> …); null = all.</summary>
    public string? ProjectType { get; set; }
    public string? Rag { get; set; }

    /// <summary>The dashboard's required parameter when the request lacks it (or it is unavailable): no widget was computed.</summary>
    public Domain.Enums.DashboardParameter? Missing { get; set; }

    /// <summary>The project picker (only on a dashboard that requires a project): the projects the department, type and RAG leave.</summary>
    public List<Portfolio.PortfolioProjectOption>? Projects { get; set; }
}

/// <summary>One department tab (F-8): a child unit of the office's root, or "Other" (<see cref="IsOther"/>, named after the office workspace).</summary>
public class DashboardDepartmentTabDto
{
    /// <summary>The value of <c>departmentId</c> / <c>?dept=</c>: the unit's id, or <c>other</c>.</summary>
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsOther { get; set; }
}

/// <summary>
/// WO-2026-12 F-8: the dashboard context a data request sends, as sent. Each value narrows the portfolio widgets and
/// never widens anything; the other widgets ignore them. Parsed by <see cref="DashboardContextRules"/> (400 for a value
/// that is not one).
/// </summary>
public sealed class DashboardContextQuery
{
    /// <summary>A department tab's key: a unit id or <c>other</c>.</summary>
    public string? DepartmentId { get; init; }
    public Guid? ProjectId { get; init; }

    /// <summary><c>Strategic</c> or <c>Operational</c> (any case).</summary>
    public string? ProjectType { get; init; }

    /// <summary><c>Red</c>, <c>Amber</c> or <c>Green</c> (any case).</summary>
    public string? Rag { get; init; }

    /// <summary><c>thisMonth</c>, <c>thisQuarter</c>, <c>thisYear</c> or <c>yyyy-MM-dd..yyyy-MM-dd</c>; none = this quarter.</summary>
    public string? Period { get; init; }

    public static readonly DashboardContextQuery None = new();
}

// ── Drill-down levels (WO-2026-11 D-5) ──────────────────────────────────────

/// <summary>The rows of a widget's action-item list counted per status (statuses with none left out).</summary>
public class ActionItemStatusCountDto
{
    public ActionTracker.Domain.Enums.ActionStatus Status { get; set; }
    public string Label { get; set; } = string.Empty;
    public int    Count { get; set; }
}

/// <summary>A project's milestones as its dashboard row counts them (<c>milestonesTotal</c>: live, not Cancelled).</summary>
public class DrillProjectMilestonesDto
{
    public Guid   ProjectId   { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public List<DrillMilestoneRowDto> Milestones { get; set; } = new();
}

public class DrillMilestoneRowDto
{
    public Guid     Id             { get; set; }
    public string   Code           { get; set; } = string.Empty;
    public string   Name           { get; set; } = string.Empty;
    public Guid     ProjectId      { get; set; }
    public bool     IsGeneral      { get; set; }
    public ActionTracker.Domain.Enums.MilestoneStatus Status { get; set; }
    public string   StatusLabel    { get; set; } = string.Empty;
    public DateTime PlannedDueDate { get; set; }
    public decimal  Completion     { get; set; }
    public bool     IsLate         { get; set; }
    /// <summary>The rows of the widget's action-item list for this milestone (<c>/items?projectId=&amp;milestoneId=</c>).</summary>
    public int      ActionCount    { get; set; }
}

/// <summary>
/// A KPI's targets and actuals as its strategy row counts them (<c>targetCount</c> / <c>actualCount</c>).
/// A list the caller may not open (KPIs.View / KpiActuals.View) is null, with the reason in its note.
/// </summary>
public class DrillKpiMeasuresDto
{
    public Guid    KpiId         { get; set; }
    public int     KpiNumber     { get; set; }
    public string  Name          { get; set; } = string.Empty;
    public string? Unit          { get; set; }
    public Guid    ObjectiveId   { get; set; }
    public string  ObjectiveCode { get; set; } = string.Empty;
    public int     Year          { get; set; }
    public List<StrategyKpiTargetRowDto>? Targets { get; set; }
    public string? TargetsNote   { get; set; }
    public List<StrategyKpiActualRowDto>? Actuals { get; set; }
    public string? ActualsNote   { get; set; }
}

// ── Action items ─────────────────────────────────────────────────────────────

/// <summary><c>actions.stats</c>: the Action Items page's seven cards.</summary>
public class ActionsStatsData
{
    public int     Total          { get; set; }
    public int     Open           { get; set; }
    public int     Completed      { get; set; }
    public int     Overdue        { get; set; }
    public int     Escalated      { get; set; }
    public decimal CompletionRate { get; set; }
    public decimal OnTimeRate     { get; set; }
}

/// <summary><c>actions.summary</c>: the Overview's five cards.</summary>
public class ActionsSummaryData
{
    public int     Total          { get; set; }
    public decimal CompletionRate { get; set; }
    public decimal OnTimeRate     { get; set; }
    public int     Escalated      { get; set; }
    public int     Overdue        { get; set; }
}

public class ActionsStatusData
{
    public int Total { get; set; }
    public List<ChartSliceDto> ByStatus { get; set; } = new();
}

public class ActionsTrendData
{
    public List<ActionTrendPointDto> Trend { get; set; } = new();
}

public class ActionsByPriorityData { public List<ChartSliceDto> ByPriority { get; set; } = new(); }
public class ActionsByDueData      { public List<ChartSliceDto> ByDue      { get; set; } = new(); }
public class ActionsByAgeData      { public List<ChartSliceDto> ByAge      { get; set; } = new(); }

public class ActionsByWorkspaceData
{
    public List<WorkspaceActionsDto> ByWorkspace { get; set; } = new();
}

/// <summary><c>staff.team-activity</c>, <c>staff.workload</c>: per person, busiest first.</summary>
public class TeamData
{
    public List<TeamMemberActivityDto> Team { get; set; } = new();
}

/// <summary><c>staff.overdue-by-person</c> (WO-2026-11 D-5): people with overdue items, most first.</summary>
public class StaffOverdueData
{
    public List<StaffMemberPerformanceDto> People { get; set; } = new();
}

/// <summary><c>actions.by-tag</c>: one row per tag (by id — tags belong to one workspace).</summary>
public class ActionsByTagData
{
    public List<TagActionsDto> Tags { get; set; } = new();
}

public class TagActionsDto
{
    public Guid   TagId          { get; set; }
    public string Name           { get; set; } = string.Empty;
    public Guid   WorkspaceId    { get; set; }
    public string WorkspaceTitle { get; set; } = string.Empty;
    public int    Total          { get; set; }
    public int    Open           { get; set; }
    public int    Completed      { get; set; }
    public int    Overdue        { get; set; }
}

// ── Projects ─────────────────────────────────────────────────────────────────

/// <summary><c>projects.stats</c>: the seven cards, with the rows their drill-downs list.</summary>
public class ProjectsStatsData
{
    public int     Total       { get; set; }
    public int     Active      { get; set; }
    public int     Completed   { get; set; }
    public int     OnTrack     { get; set; }
    public int     AtRisk      { get; set; }
    public int     Delayed     { get; set; }
    public decimal AvgProgress { get; set; }
    public List<ProjectRowDto> Projects { get; set; } = new();
}

/// <summary>Health, status, type split, progress bands, health by workspace, attention: grouped in the browser as today.</summary>
public class ProjectRowsData
{
    public int Total { get; set; }
    public List<ProjectRowDto> Projects { get; set; } = new();
}

public class ProjectMilestonesData
{
    public int MilestonesTotal     { get; set; }
    public int MilestonesCompleted { get; set; }
    public int MilestonesDelayed   { get; set; }
    public int MilestonesDueSoon   { get; set; }
    public List<MilestoneRowDto> Milestones { get; set; } = new();
}

/// <summary><c>projects.by-classification</c>: one group per internal classification, plus "Not classified".</summary>
public class ProjectsByClassificationData
{
    public List<ClassificationProjectsDto> Groups { get; set; } = new();
    public List<ProjectRowDto> Projects { get; set; } = new();
}

public class ClassificationProjectsDto
{
    /// <summary>Null = the projects without an internal classification.</summary>
    public Guid?   ClassificationId { get; set; }
    public string  Name             { get; set; } = string.Empty;
    public bool    IsActive         { get; set; } = true;
    public Guid?   WorkspaceId      { get; set; }
    public string? WorkspaceTitle   { get; set; }
    public int     Total            { get; set; }
    public int     Completed        { get; set; }
    public int     OnTrack          { get; set; }
    public int     AtRisk           { get; set; }
    public int     Delayed          { get; set; }
    public int     NotUnderWay      { get; set; }
    public List<Guid> ProjectIds    { get; set; } = new();
}

/// <summary><c>projects.behind-baseline</c>: planned end later than the baseline end.</summary>
public class BehindBaselineData
{
    public List<BaselineSlipProjectDto>   Projects   { get; set; } = new();
    public List<BaselineSlipMilestoneDto> Milestones { get; set; } = new();
}

public class BaselineSlipProjectDto
{
    public Guid     Id              { get; set; }
    public string   Code            { get; set; } = string.Empty;
    public string   Name            { get; set; } = string.Empty;
    public Guid     WorkspaceId     { get; set; }
    public string   WorkspaceTitle  { get; set; } = string.Empty;
    public int      Status          { get; set; }
    public string   StatusLabel     { get; set; } = string.Empty;
    public DateTime BaselineEndDate { get; set; }
    public DateTime PlannedEndDate  { get; set; }
    /// <summary>Calendar days the planned end lies after the baseline end.</summary>
    public int      SlipDays        { get; set; }
}

public class BaselineSlipMilestoneDto
{
    public Guid     Id              { get; set; }
    public string   Code            { get; set; } = string.Empty;
    public string   Name            { get; set; } = string.Empty;
    public Guid     ProjectId       { get; set; }
    public string   ProjectCode     { get; set; } = string.Empty;
    public string   ProjectName     { get; set; } = string.Empty;
    public int      Status          { get; set; }
    public string   StatusLabel     { get; set; } = string.Empty;
    public DateTime BaselineDueDate { get; set; }
    public DateTime PlannedDueDate  { get; set; }
    public int      SlipDays        { get; set; }
}

// ── Strategy ─────────────────────────────────────────────────────────────────

public class StrategyKpiHealthData
{
    public int Year { get; set; }
    public decimal? AvgAchievement { get; set; }
    public List<StrategyKpiRowDto> KpiRows { get; set; } = new();
    /// <summary>WO-2026-15 DB-2: see <see cref="Dashboard.DTOs.StrategyDashboardDto.NoLinkedStrategy"/>.</summary>
    public bool? NoLinkedStrategy { get; set; }
}

/// <summary><c>strategy.objectives-ranked</c>: objectives, with the KPI rows an objective's drill-down lists.</summary>
public class StrategyObjectivesData
{
    public int Year { get; set; }
    public List<StrategyObjectiveRowDto> ObjectiveRows { get; set; } = new();
    public List<StrategyKpiRowDto> KpiRows { get; set; } = new();
    /// <summary>WO-2026-15 DB-2: see <see cref="Dashboard.DTOs.StrategyDashboardDto.NoLinkedStrategy"/>.</summary>
    public bool? NoLinkedStrategy { get; set; }
}

public class StrategyKpisData
{
    public int Year { get; set; }
    public List<StrategyKpiRowDto> KpiRows { get; set; } = new();
    /// <summary>WO-2026-15 DB-2: see <see cref="Dashboard.DTOs.StrategyDashboardDto.NoLinkedStrategy"/>.</summary>
    public bool? NoLinkedStrategy { get; set; }
}

public class StrategyProjectsData
{
    public List<ProjectRowDto> ProjectRows { get; set; } = new();
    /// <summary>WO-2026-15 DB-2: see <see cref="Dashboard.DTOs.StrategyDashboardDto.NoLinkedStrategy"/>.</summary>
    public bool? NoLinkedStrategy { get; set; }
}

public class StrategyPlansData
{
    public List<StrategyPlanRowDto> PlanRows { get; set; } = new();
    /// <summary>WO-2026-15 DB-2: see <see cref="Dashboard.DTOs.StrategyDashboardDto.NoLinkedStrategy"/>.</summary>
    public bool? NoLinkedStrategy { get; set; }
}

// ── Risks ────────────────────────────────────────────────────────────────────

/// <summary><c>risks.by-rating</c>: active risks (every status but Closed) by rating, with the rows behind each.</summary>
public class RisksByRatingData
{
    public int Total { get; set; }
    public List<ChartSliceDto> ByRating { get; set; } = new();
    public List<DashboardRiskRowDto> Risks { get; set; } = new();
}

/// <summary><c>risks.top-open</c>: active risks, highest score first.</summary>
public class TopRisksData
{
    public int Total { get; set; }
    public List<DashboardRiskRowDto> Risks { get; set; } = new();
}

public class DashboardRiskRowDto
{
    public Guid      Id             { get; set; }
    public string    Code           { get; set; } = string.Empty;
    public string    Title          { get; set; } = string.Empty;
    public Guid      ProjectId      { get; set; }
    public string    ProjectCode    { get; set; } = string.Empty;
    public string    ProjectName    { get; set; } = string.Empty;
    public string    WorkspaceTitle { get; set; } = string.Empty;
    public int       Rating         { get; set; }
    public string    RatingLabel    { get; set; } = string.Empty;
    public int       Score          { get; set; }
    public int       Status         { get; set; }
    public string    StatusLabel    { get; set; } = string.Empty;
    public DateTime? DueDate        { get; set; }
    public bool      IsOverdue      { get; set; }
    public string?   OwnerName      { get; set; }
}
