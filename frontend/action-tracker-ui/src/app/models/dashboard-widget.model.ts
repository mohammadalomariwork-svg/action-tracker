// Dashboard widgets (WO-2026-11 D-2). A widget is drawn from a WidgetState: the data
// (a slice of an existing dashboard response, under the same property names), and
// whether it is still loading or failed to load. The existing dashboard pages build
// the state from their own requests; a stored dashboard gets it from
// GET /api/dashboards/{id}/data (WidgetDataDto.data).

import {
  ActionItemsDashboard, ActionTrendPoint, ChartSlice, MilestoneRow, MyActionsDashboard,
  ProjectRow, ProjectsDashboard, StrategyDashboard, StrategyKpiRow, StrategyObjectiveRow, StrategyPlanRow,
  TeamMemberActivity, WorkspaceActions,
} from '../core/models/dashboard-analytics.model';
import { ActionItem } from '../core/models/action-item.model';
import { WorkspaceSummary } from '../features/workspaces/models/workspace.model';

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
  | 'risks.by-rating' | 'risks.top-open';

/** What a widget is drawn from. `data` is null while loading and after a failure. */
export interface WidgetState<T> {
  readonly data: T | null;
  readonly loading: boolean;
  readonly failed: boolean;
}

/** A widget's stored settings; a missing one takes its catalogue default. */
export type WidgetSettingValues = Readonly<Record<string, number>>;

/**
 * The stored widget a drill-down belongs to. When set, the drill-down lists its
 * action items through GET /api/dashboards/{dashboardId}/widgets/{widgetId}/items,
 * whose scope the server sets.
 */
export interface WidgetRef {
  dashboardId: string;
  widgetId: string;
}

/** One setting of the catalogue schema (WidgetSettingDefinition). Whole numbers only. */
export interface WidgetSettingField {
  name: string;
  label: string;
  min: number;
  max: number;
  default: number;
}

/** The client's copy of one catalogue entry: what the registry and the settings form need. */
export interface WidgetCatalogEntry {
  key: WidgetKey;
  defaultColSpan: number;
  settings: WidgetSettingField[];
}

// ── Responses of the widget data routes ──────────────────────────────────────

export interface WidgetData {
  widgetId: string;
  widgetKey: WidgetKey;
  /** As stored; missing settings take their default. */
  settings: WidgetSettingValues;
  /** Null when the widget has no data yet (the three D-5 staff widgets). */
  data: unknown;
  note: string | null;
}

export interface DashboardData {
  dashboardId: string;
  year: number;
  widgets: WidgetData[];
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
export interface StrategyKpiHealthData { year: number; avgAchievement: number | null; kpiRows: StrategyKpiRow[] }
export interface StrategyObjectivesData { year: number; objectiveRows: StrategyObjectiveRow[]; kpiRows: StrategyKpiRow[] }
export interface StrategyKpisData { year: number; kpiRows: StrategyKpiRow[] }
export interface StrategyProjectsData { projectRows: ProjectRow[] }
export interface StrategyPlansData { planRows: StrategyPlanRow[] }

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
