// Dashboard widgets (WO-2026-11 D-2). A widget is drawn from a WidgetState: the data
// (a slice of an existing dashboard response, under the same property names), and
// whether it is still loading or failed to load. DashboardViewComponent builds the state
// from GET /api/dashboards/{id}/data (WidgetDataDto.data).

import {
  ActionItemsDashboard, ActionTrendPoint, ChartSlice, MilestoneRow, MyActionsDashboard,
  ProjectRow, ProjectsDashboard, StrategyDashboard, StrategyKpiRow, StrategyObjectiveRow, StrategyPlanRow,
  TeamMemberActivity, WorkspaceActions,
} from '../core/models/dashboard-analytics.model';
import { ActionItem, ActionStatusName } from '../core/models/action-item.model';
import { WorkspaceSummary } from '../features/workspaces/models/workspace.model';
import { MilestoneStatusName } from '../features/projects/models/milestone.models';
import { KpiActualPeriodType, KpiDirection } from './kpi-actual.model';

/** Every key of the widget catalogue (WidgetCatalog.cs). */
export type WidgetKey =
  | 'strategy.stats' | 'strategy.kpi-health' | 'strategy.objectives-ranked' | 'strategy.kpis-weakest'
  | 'strategy.projects' | 'strategy.plans'
  | 'projects.stats' | 'projects.health' | 'projects.status' | 'projects.type-split' | 'projects.progress-bands'
  | 'projects.health-by-workspace' | 'projects.attention' | 'projects.milestones' | 'projects.by-classification'
  | 'projects.portfolio' | 'projects.behind-baseline'
  | 'actions.stats' | 'actions.summary' | 'actions.status' | 'actions.created-vs-completed' | 'actions.by-priority'
  | 'actions.by-due' | 'actions.by-age' | 'actions.by-workspace' | 'actions.my-actions' | 'actions.recent' | 'actions.by-tag'
  | 'staff.team-activity' | 'staff.workload' | 'staff.on-time-ranking' | 'staff.overdue-by-person' | 'staff.scorecard'
  | 'risks.by-rating' | 'risks.top-open'
  // WO-2026-12 W-1: the portfolio overview widgets (models/portfolio-widget.model.ts).
  | 'portfolio.stats' | 'portfolio.department-health' | 'portfolio.attention' | 'portfolio.type-split'
  | 'portfolio.upcoming-gates' | 'office.actions-by-department'
  // WO-2026-12 W-2: the department view widgets (models/department-view-widget.model.ts).
  | 'portfolio.project-table' | 'portfolio.baseline-vs-forecast' | 'office.actions-list'
  // WO-2026-12 W-3: the project drill-down widgets (models/project-widget.model.ts).
  | 'project.header' | 'project.stats' | 'project.milestones' | 'project.progress-history' | 'project.decisions'
  | 'project.risks-issues' | 'project.latest-status'
  // WO-2026-12 W-4: the office action tracker widgets (models/office-tracker-widget.model.ts).
  | 'office.actions-stats' | 'office.actions-tracker' | 'office.actions-by-owner' | 'office.actions-by-source'
  | 'office.actions-closed-per-week'
  // WO-2026-12 W-5: the portfolio roadmap widgets (models/roadmap-widget.model.ts).
  | 'roadmap.gantt' | 'roadmap.load-by-month' | 'roadmap.watch-list';

/** What a widget is drawn from. `data` is null while loading and after a failure. */
export interface WidgetState<T> {
  readonly data: T | null;
  readonly loading: boolean;
  readonly failed: boolean;
}

/**
 * One stored setting value, by its type (WO-2026-12 F-6): a whole number, true / false, an option value, or a list
 * of option values.
 */
export type WidgetSettingValue = number | boolean | string | readonly string[];

/** A widget's stored settings; a missing one takes its catalogue default. */
export type WidgetSettingValues = Readonly<Record<string, WidgetSettingValue>>;

/**
 * The stored widget a drill-down belongs to. When set, the drill-down lists its
 * action items through GET /api/dashboards/{dashboardId}/widgets/{widgetId}/items,
 * whose scope the server sets.
 */
export interface WidgetRef {
  dashboardId: string;
  widgetId: string;
}

/** One option of a choice setting: the stored value and the words shown. */
export interface WidgetSettingOption {
  value: string;
  label: string;
}

interface WidgetSettingFieldBase {
  name: string;
  label: string;
}

/** A whole number inside a range. The client copy leaves `type` out (as before F-6); the API sends "integer". */
export interface IntegerSettingField extends WidgetSettingFieldBase {
  type?: 'integer';
  min: number;
  max: number;
  default: number;
}

/** A switch (WO-2026-12 F-6). */
export interface BooleanSettingField extends WidgetSettingFieldBase {
  type: 'boolean';
  default: boolean;
}

/** One of a fixed list (WO-2026-12 F-6); exact case. */
export interface ChoiceSettingField extends WidgetSettingFieldBase {
  type: 'choice';
  options: WidgetSettingOption[];
  default: string;
}

/** At least one of a fixed list, each once, in the order given (WO-2026-12 F-6). */
export interface MultiChoiceSettingField extends WidgetSettingFieldBase {
  type: 'multiChoice';
  options: WidgetSettingOption[];
  default: string[];
}

/**
 * One setting of the catalogue schema (WidgetSettingDefinition): name, label, type and default — a range for whole
 * numbers, options for the choice types.
 */
export type WidgetSettingField = IntegerSettingField | BooleanSettingField | ChoiceSettingField | MultiChoiceSettingField;

/** The client's copy of one catalogue entry: what the registry and the settings form need. */
export interface WidgetCatalogEntry {
  key: WidgetKey;
  defaultColSpan: number;
  settings: WidgetSettingField[];
}

// ── The dashboards assigned to the caller (GET /api/dashboards/mine) ─────────

/**
 * How a widget's figures relate to the workspace chosen on a dashboard (WO-2026-15 DB-1, `WidgetWorkspaceFilter`):
 * every figure follows it, only its project figures do (`strategy.stats`, `strategy.objectives-ranked`), or none do.
 * WO-2026-12 W-1: `office` — the chosen workspace is the office; the figures cover it, the workspaces under its org
 * unit and the projects that unit owns (the portfolio widgets).
 */
export type WidgetWorkspaceFilter = 'follows' | 'partly' | 'none' | 'office';

/** One widget of a dashboard, as the caller may see it. */
export interface DashboardViewWidget {
  id: string;
  widgetKey: WidgetKey;
  /** The override, else the catalogue's title. */
  title: string;
  /** The override alone; missing = the widget keeps the title it draws itself. */
  customTitle?: string | null;
  /** The widget measures the year of the data request. */
  takesYear: boolean;
  /** How its figures relate to a chosen workspace (WO-2026-15 DB-1). */
  workspaceFilter: WidgetWorkspaceFilter;
  /** 1 = a third, 3 = the whole row; two 2-wide widgets next to each other share a row (dashboard-rows.util.ts). */
  colSpan: number;
  sortOrder: number;
  settings: WidgetSettingValues;
}

/**
 * The system dashboards' keys (SystemDashboards.cs; `staff` since WO-2026-11 D-5; the five `exec-` dashboards — for the
 * VP role — since WO-2026-12 W-6).
 */
export type SystemDashboardKey = 'overview' | 'actions' | 'projects' | 'strategy' | 'staff'
  | 'exec-overview' | 'exec-department' | 'exec-project' | 'exec-actions' | 'exec-roadmap';

/**
 * A dashboard assigned to the caller, with the widgets shown to them. No widgets = nothing
 * on it is for them: it has no tab and is never the first dashboard.
 */
export interface DashboardView {
  id: string;
  name: string;
  description?: string | null;
  isSystem: boolean;
  systemKey?: SystemDashboardKey | null;
  sortOrder: number;
  assignedVia: 'user' | 'group' | 'role' | 'everyone';
  widgets: DashboardViewWidget[];
  /** WO-2026-12 F-8: the context settings; missing when every one is at its default (DashboardContextSettingsDto). */
  context?: DashboardContextSettings | null;
  /**
   * WO-2026-15 DB-3: true when `widgets` are in the user's own order (saved with PUT …/my-layout); missing in the
   * standard order. Each widget's `sortOrder` stays the standard one.
   */
  ownOrder?: boolean | null;
}

// ── Dashboard context (WO-2026-12 F-8) ───────────────────────────────────────

/** DashboardParameter as the API writes it. */
export type DashboardParameterName = 'none' | 'department' | 'project';
/** DashboardPaperSize as the API writes it. */
export type DashboardPaperSizeName = 'a4Landscape' | 'a3Landscape';

/** Which filter-bar controls a dashboard shows. */
export interface DashboardFilterBar {
  departments: boolean;
  projectType: boolean;
  rag: boolean;
  period: boolean;
}

/**
 * The dashboards a dashboard drills to, by id; missing = none (a department click filters the dashboard, a project
 * click opens the project page). On the viewer's routes only dashboards the viewer has are named.
 */
export interface DashboardDrillTargets {
  department?: string | null;
  project?: string | null;
  tracker?: string | null;
  roadmap?: string | null;
}

/** A dashboard's context settings (DashboardContextSettingsDto). */
export interface DashboardContextSettings {
  filterBar: DashboardFilterBar;
  /** Opened without it, the dashboard shows a picker instead of figures. */
  requires: DashboardParameterName;
  drillTargets: DashboardDrillTargets;
  paperSize: DashboardPaperSizeName;
}

/** PortfolioStates (a plain string on the API, not an enum). */
export type PortfolioOfficeState = 'Ready' | 'ChooseWorkspace' | 'NoWorkspace' | 'WorkspaceUnavailable';

/** The office workspace the context is for (PortfolioOfficeDto). */
export interface DashboardOffice {
  workspaceId: string;
  title: string;
  /** Pinned by the dashboard: viewers get no choice. */
  isPinned: boolean;
  orgUnitId?: string | null;
  orgUnitName?: string | null;
  hasOrgUnit: boolean;
}

/** One department tab after "All departments": a child unit of the office's root, or "Other" (named after the office workspace). */
export interface DashboardDepartmentTab {
  /** The value of `?dept=` / `departmentId`: the unit's id, or `other`. */
  key: string;
  name: string;
  isOther: boolean;
}

/** One project of the project picker (PortfolioProjectOption). */
export interface DashboardProjectOption {
  id: string;
  code: string;
  name: string;
  departmentId?: string | null;
  departmentName?: string | null;
  /** Red / Amber / Green; missing = none (not under way). */
  rag?: string | null;
}

/**
 * The context of a data answer (DashboardDataContextDto) — only for a dashboard that shows a filter-bar control or
 * requires a parameter. A department or project that is unknown, hidden or filtered out is answered alike:
 * `…Unavailable`, no id, no name.
 */
export interface DashboardDataContext {
  /** "Data as of". */
  computedAt: string;
  /** As the address carries it (`thisQuarter` when none was asked for), and its days (yyyy-MM-dd, inclusive). */
  period: string;
  periodFrom: string;
  periodTo: string;
  officeState: PortfolioOfficeState;
  officeMessage?: string | null;
  office?: DashboardOffice | null;
  departments: DashboardDepartmentTab[];
  departmentId?: string | null;
  departmentName?: string | null;
  departmentUnavailable?: boolean | null;
  projectId?: string | null;
  projectCode?: string | null;
  projectName?: string | null;
  projectUnavailable?: boolean | null;
  /** Strategic / Operational; missing = all. */
  projectType?: string | null;
  /** Red / Amber / Green; missing = all. */
  rag?: string | null;
  /** The required parameter the request lacks (or names unavailable): no widget was computed. */
  missing?: Exclude<DashboardParameterName, 'none'> | null;
  /** The project picker — only on a dashboard that requires a project. */
  projects?: DashboardProjectOption[] | null;
}

// ── Responses of the widget data routes ──────────────────────────────────────
// The API leaves null properties out.

export interface WidgetData {
  widgetId: string;
  widgetKey: WidgetKey;
  /** As stored; missing settings take their default. */
  settings: WidgetSettingValues;
  /** Missing when the widget has no data provider (none since D-5) or it failed to load. */
  data?: unknown;
  note?: string | null;
  /** This widget could not be loaded while the rest of the dashboard could; its own route tries again. */
  failed: boolean;
}

/** A workspace the caller can narrow a dashboard to. */
export interface DashboardWorkspaceOption {
  id: string;
  title: string;
}

export interface DashboardData {
  dashboardId: string;
  year: number;
  widgets: WidgetData[];
  /** The workspaces the dashboard covers for the caller, whatever workspace was chosen. */
  workspaces: DashboardWorkspaceOption[];
  /** WO-2026-12 F-8: only for a dashboard that uses the context. */
  context?: DashboardDataContext | null;
}

/**
 * The context values a portfolio widget is narrowed by (WO-2026-12 F-8); every other widget ignores them. The item
 * routes take them too, without the project (there `projectId` stays the list's own filter).
 */
export interface DashboardContextValues {
  /** A department tab's key: a unit id or `other`. */
  departmentId?: string;
  projectType?: string;
  rag?: string;
  /** thisMonth / thisQuarter / thisYear / yyyy-MM-dd..yyyy-MM-dd; missing = this quarter. */
  period?: string;
}

/** What a dashboard is shown for: the strategy widgets' year, the workspace it is narrowed to and (F-8) its context. */
export interface DashboardDataOptions extends DashboardContextValues {
  year?: number;
  workspaceId?: string;
  projectId?: string;
}

// ── Data of each widget (WidgetDataDtos.cs) ─────────────────────────────────

export type ActionsStatsData = Pick<ActionItemsDashboard,
  'total' | 'open' | 'completed' | 'overdue' | 'escalated' | 'completionRate' | 'onTimeRate'>;
export type ActionsSummaryData = Pick<ActionItemsDashboard,
  'total' | 'completionRate' | 'onTimeRate' | 'escalated' | 'overdue'>;
export type ActionsStatusData = Pick<ActionItemsDashboard, 'total' | 'byStatus'>;
export interface ActionsTrendData { trend: ActionTrendPoint[] }
export interface ActionsByPriorityData { byPriority: ChartSlice[] }
export interface ActionsByDueData { byDue: ChartSlice[] }
export interface ActionsByAgeData { byAge: ChartSlice[] }
export interface ActionsByWorkspaceData { byWorkspace: WorkspaceActions[] }
export type MyActionsData = MyActionsDashboard;
/** The page of the latest items (PagedResult); only `items` is drawn. */
export interface ActionsRecentData { items: ActionItem[] }

export interface TagActions {
  tagId: string;
  name: string;
  workspaceId: string;
  workspaceTitle: string;
  total: number;
  open: number;
  completed: number;
  overdue: number;
}
export interface ActionsByTagData { tags: TagActions[] }

export interface TeamData { team: TeamMemberActivity[] }

export type ProjectsStatsData = Pick<ProjectsDashboard,
  'total' | 'active' | 'completed' | 'onTrack' | 'atRisk' | 'delayed' | 'avgProgress' | 'projects'>;
export interface ProjectRowsData { total: number; projects: ProjectRow[] }
export interface ProjectMilestonesData {
  milestonesTotal: number;
  milestonesCompleted: number;
  milestonesDelayed: number;
  milestonesDueSoon: number;
  milestones: MilestoneRow[];
}

export interface ClassificationProjects {
  /** Null = the projects without an internal classification ("Not classified"). */
  classificationId: string | null;
  name: string;
  isActive: boolean;
  workspaceId: string | null;
  workspaceTitle: string | null;
  total: number;
  completed: number;
  onTrack: number;
  atRisk: number;
  delayed: number;
  notUnderWay: number;
  projectIds: string[];
}
export interface ProjectsByClassificationData { groups: ClassificationProjects[]; projects: ProjectRow[] }

export type PortfolioData = WorkspaceSummary;

export interface BaselineSlipProject {
  id: string;
  code: string;
  name: string;
  workspaceId: string;
  workspaceTitle: string;
  status: number;
  statusLabel: string;
  baselineEndDate: string;
  plannedEndDate: string;
  /** Calendar days the planned end lies after the baseline end. */
  slipDays: number;
}
export interface BaselineSlipMilestone {
  id: string;
  code: string;
  name: string;
  projectId: string;
  projectCode: string;
  projectName: string;
  status: number;
  statusLabel: string;
  baselineDueDate: string;
  plannedDueDate: string;
  slipDays: number;
}
export interface BehindBaselineData { projects: BaselineSlipProject[]; milestones: BaselineSlipMilestone[] }

export type StrategyStatsData = StrategyDashboard;
/** WO-2026-15 DB-2 (Q11): every strategy widget's data says when its workspaces have no strategy (see StrategyDashboard). */
interface StrategyLinkState { noLinkedStrategy?: boolean }
export interface StrategyKpiHealthData extends StrategyLinkState { year: number; avgAchievement: number | null; kpiRows: StrategyKpiRow[] }
export interface StrategyObjectivesData extends StrategyLinkState { year: number; objectiveRows: StrategyObjectiveRow[]; kpiRows: StrategyKpiRow[] }
export interface StrategyKpisData extends StrategyLinkState { year: number; kpiRows: StrategyKpiRow[] }
export interface StrategyProjectsData extends StrategyLinkState { projectRows: ProjectRow[] }
export interface StrategyPlansData extends StrategyLinkState { planRows: StrategyPlanRow[] }

/** An active risk (every status but Closed). `rating` is RiskRating: 0 Critical … 3 Low. */
export interface DashboardRiskRow {
  id: string;
  code: string;
  title: string;
  projectId: string;
  projectCode: string;
  projectName: string;
  workspaceTitle: string;
  rating: number;
  ratingLabel: string;
  score: number;
  status: number;
  statusLabel: string;
  dueDate: string | null;
  isOverdue: boolean;
  ownerName: string | null;
}
export interface RisksByRatingData { total: number; byRating: ChartSlice[]; risks: DashboardRiskRow[] }
export interface TopRisksData { total: number; risks: DashboardRiskRow[] }

// ── Staff performance (WO-2026-11 D-5, StaffPerformanceRules in DashboardRules.cs) ──

/**
 * One person's figures, counted over the action items in the widget's scope only.
 * The rates are missing (null left out) when there is nothing to rate.
 */
export interface StaffMember {
  userId: string;
  userName: string;
  /** Planned end in the period; Deferred and Cancelled left out. */
  assigned: number;
  /** Done with an actual end in the period. */
  completed: number;
  /** Completed, actual end on or after the reliable day and not after the planned end (by date). */
  onTime: number;
  late: number;
  /** Completed in the period with an actual end before the reliable day: neither on time nor late. */
  notJudged: number;
  /** On time ÷ (on time + late), %. */
  onTimeRate?: number | null;
  avgDaysLate?: number | null;
  overdue: number;
  maxDaysOverdue?: number | null;
  open: number;
}

/** `staff.on-time-ranking`, `staff.scorecard`: the period, how many completions were not judged, the people. */
export interface StaffPerformanceData {
  periodDays: number;
  periodStart: string;
  periodEnd: string;
  /** Actual ends before this day are completed but not judged; missing = every one is judged. */
  actualDatesReliableFrom?: string | null;
  notJudgedItems: number;
  noActualEndItems: number;
  people: StaffMember[];
}

/** `staff.overdue-by-person`: people with overdue items, most first. */
export interface StaffOverdueData { people: StaffMember[] }

/**
 * A staff figure's list on GET …/widgets/{widgetId}/items?measure= (the period is the one stored
 * on the widget). Overdue and open use the list's `overdueOnly` / `openOnly` filters instead.
 */
export type StaffMeasure = 'assigned' | 'completed' | 'onTime' | 'late' | 'notJudged' | 'noActualEnd';

/**
 * WO-2026-12 W-4: the office action tracker's own measures (OfficeTrackerRules.Measure*) — taken only by its widgets'
 * /items: items with a pending extension request, the closures an average days to close is taken over, the items
 * created in the period.
 */
export type OfficeTrackerMeasure = 'extensionRequest' | 'daysToClose' | 'created';

/** What a widget's /items takes as `measure` (the period is the one stored on the widget). */
export type ItemsMeasure = StaffMeasure | OfficeTrackerMeasure;

// ── Drill-down levels (WO-2026-11 D-5) ───────────────────────────────────────

/** GET …/items/status-counts: the rows of a list per status, in status order (none left out). */
export interface ActionItemStatusCount {
  status: ActionStatusName;
  label: string;
  count: number;
}

/** GET …/projects/{projectId}/milestones: a project row's milestones (its `milestonesTotal`). */
export interface DrillMilestoneRow {
  id: string;
  code: string;
  name: string;
  projectId: string;
  isGeneral: boolean;
  status: MilestoneStatusName;
  statusLabel: string;
  plannedDueDate: string;
  completion: number;
  isLate: boolean;
  /** The rows of the widget's list for this milestone. */
  actionCount: number;
}
export interface DrillProjectMilestones {
  projectId: string;
  projectCode: string;
  projectName: string;
  milestones: DrillMilestoneRow[];
}

export interface KpiTargetRow {
  id: string;
  year: number;
  month: number;
  target: number;
  direction: KpiDirection;
}
export interface KpiActualRow {
  id: string;
  kpiTargetId: string;
  periodType: KpiActualPeriodType;
  periodIndex: number;
  year: number;
  actualValue: number;
  target: number;
  achievement: number;
  health: string;
  healthLabel: string;
}
/** GET …/kpis/{kpiId}/measures: what a KPI row counted. A list the caller may not open is missing, with its note. */
export interface DrillKpiMeasures {
  kpiId: string;
  kpiNumber: number;
  name: string;
  unit?: string | null;
  objectiveId: string;
  objectiveCode: string;
  year: number;
  targets?: KpiTargetRow[] | null;
  targetsNote?: string | null;
  actuals?: KpiActualRow[] | null;
  actualsNote?: string | null;
}
