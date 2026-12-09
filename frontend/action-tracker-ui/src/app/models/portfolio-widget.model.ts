// WO-2026-12 W-1 — the data of the portfolio overview widgets (PortfolioWidgetDtos.cs). Every figure, flag and colour
// band is the server's (PortfolioWidgetRules); the client formats and draws. "Actions done" is ProjectRules.Progress
// and every "vs plan" compares it with the planned % (AM-11) — Completion is never shown against plan.
// Dates are ISO strings; `yyyy-MM-dd` for the period; null properties are left out by the API.

import { PortfolioOfficeState } from './dashboard-widget.model';

/** Red / Amber / Green (PortfolioRules.Rag*). */
export type RagName = 'Red' | 'Amber' | 'Green';

/** What every portfolio widget carries besides its figures (PortfolioWidgetData). */
export interface PortfolioWidgetFrame {
  state: PortfolioOfficeState;
  /** The sentence shown instead of the figures (not Ready), or "no org unit" beside them. */
  message?: string | null;
  /** The office workspace — the drill-downs' `createdByOfficeOf`. */
  officeWorkspaceId?: string | null;
  officeTitle?: string | null;
  /** The office has an org unit: its projects are grouped by department (AM-1). */
  hasDepartments: boolean;
  asOf: string;
  periodFrom: string;
  periodTo: string;
}

/** A project as the W-1 widgets list it (PortfolioProjectRef). */
export interface PortfolioProjectRef {
  id: string;
  code: string;
  name: string;
  /** The department tab's key (a unit id or `other`); missing when the office has no org unit. */
  departmentKey?: string | null;
  departmentName?: string | null;
  /** 1 Operational, 2 Strategic (`ProjectType`). */
  projectType: number;
  typeLabel: string;
  classificationName?: string | null;
  statusLabel: string;
  rag: RagName;
  /** Actions done (`ProjectRules.Progress`) and the planned % (missing without a baseline). */
  actionsDone: number;
  plannedPercent?: number | null;
  varianceWorkingDays?: number | null;
  isBehindSchedule: boolean;
  plannedEndDate: string;
  decisionsPending: number;
  decisionsOld: number;
  highRisks: number;
}

/** A milestone as the W-1 widgets list it (PortfolioMilestoneRef). */
export interface PortfolioMilestoneRef {
  id: string;
  code: string;
  name: string;
  projectId: string;
  projectCode: string;
  projectName: string;
  departmentKey?: string | null;
  departmentName?: string | null;
  plannedDueDate: string;
  baselineDueDate?: string | null;
  /** PortfolioRules.Forecast* (`Done`, `DoneLate`, `OnTrack`, `AtRisk`, `Overdue` …) and its words. */
  forecast?: string | null;
  forecastLabel?: string | null;
  varianceWorkingDays?: number | null;
  isGate: boolean;
  isKeyMilestone: boolean;
  /** Behind "milestones on time": baseline due in the period, and on time. */
  dueInPeriod: boolean;
  onTimeInPeriod: boolean;
  /** "Milestones next 30 days" and its overdue ones. */
  next30: boolean;
  overdue: boolean;
}

/** The tiles of `portfolio.stats` (the setting's values). */
export type PortfolioTile =
  | 'active' | 'health' | 'milestonesOnTime' | 'behind' | 'doneVsPlan' | 'milestonesNext30' | 'officeActions'
  | 'decisions' | 'highRisks';

/** "Actions done vs plan" over a set of projects (PortfolioWidgetRules.DoneVsPlan, AM-11). */
export interface DoneVsPlanFigures {
  /** Projects with a baseline — the ones compared. */
  compared: number;
  actionsDone?: number | null;
  plan?: number | null;
  /** Done − plan as shown (negative = behind). */
  gapPoints?: number | null;
}

export interface PortfolioStatsData extends PortfolioWidgetFrame, DoneVsPlanFigures {
  tiles: PortfolioTile[];
  activeProjects: number;
  strategic: number;
  operational: number;
  green: number;
  amber: number;
  red: number;
  milestonesDueInPeriod: number;
  milestonesOnTimeInPeriod: number;
  milestonesOnTimePercent?: number | null;
  behindSchedule: number;
  withoutBaseline: number;
  milestonesNext30: number;
  milestonesOverdue: number;
  officeActionsOpen: number;
  officeActionsOverdue: number;
  officeActionsDueThisWeek: number;
  decisionsPending: number;
  decisionsOld: number;
  decisionOldAfterDays: number;
  highRisks: number;
  projects: PortfolioProjectRef[];
  milestones: PortfolioMilestoneRef[];
}

/** The columns of `portfolio.department-health` (the setting's values). */
export type DepartmentHealthColumn =
  | 'type' | 'rag' | 'doneVsPlan' | 'milestonesNext30' | 'milestonesOverdue' | 'officeOpen' | 'officeOverdue' | 'trend';

/** Worse / Better / Same, or None without last week's snapshot. */
export type DepartmentTrend = 'Worse' | 'Better' | 'Same' | 'None';

export interface PortfolioDepartmentHealthRow extends DoneVsPlanFigures {
  /** The department tab's key: a unit id, or `other`. */
  key: string;
  name: string;
  isOther: boolean;
  headName?: string | null;
  underWay: number;
  strategic: number;
  operational: number;
  red: number;
  amber: number;
  green: number;
  milestonesNext30: number;
  milestonesOverdue: number;
  officeActionsOpen: number;
  officeActionsOverdue: number;
  trend: DepartmentTrend;
  trendLabel: string;
}

export interface PortfolioDepartmentHealthData extends PortfolioWidgetFrame {
  columns: DepartmentHealthColumn[];
  departments: PortfolioDepartmentHealthRow[];
  projects: PortfolioProjectRef[];
  milestones: PortfolioMilestoneRef[];
}

export interface PortfolioAttentionRow {
  project: PortfolioProjectRef;
  /** `update`, `risk` or `rule` — where the issue comes from. */
  issueSource?: 'update' | 'risk' | 'rule' | null;
  issue?: string | null;
  /** `decision` (with its id) or `update`. */
  askSource?: 'decision' | 'update' | null;
  ask?: string | null;
  askDecisionId?: string | null;
  isStale: boolean;
}

export interface PortfolioAttentionData extends PortfolioWidgetFrame {
  includeAmber: boolean;
  /** Every Red (and Amber) project, worst first; the widget shows the first `topN`. */
  rows: PortfolioAttentionRow[];
  total: number;
}

export interface OfficeActionsDepartmentRow {
  /** The department tab's key; missing when the office has no org unit (one row) and on the total. */
  key?: string | null;
  name: string;
  isOther: boolean;
  /** The department is a tab of the filter bar (it holds a project the viewer sees). */
  isTab: boolean;
  open: number;
  overdue: number;
  dueThisWeek: number;
  closedOnTime: number;
  closedLate: number;
  onTimePercent?: number | null;
}

export interface OfficeAgeBar {
  /** `0-7`, `8-30`, `31-60`, `60+` — the list filter `officeAgeBucket`. */
  key: string;
  label: string;
  count: number;
}

export interface OfficeActionsByDepartmentData extends PortfolioWidgetFrame {
  periodDays: number;
  showAgeing: boolean;
  departments: OfficeActionsDepartmentRow[];
  total: OfficeActionsDepartmentRow;
  ageing: OfficeAgeBar[];
}

export interface PortfolioTypeSplitRow extends DoneVsPlanFigures {
  /** `Strategic` / `Operational`, or a classification id / `none`. */
  key: string;
  label: string;
  /** The type the row stands for (sets the dashboard's type filter); missing for a classification row. */
  projectType?: 'Strategic' | 'Operational' | null;
  projects: number;
  red: number;
  amber: number;
  green: number;
  behindSchedule: number;
  projectIds: string[];
}

export interface PortfolioTypeSplitData extends PortfolioWidgetFrame {
  groupBy: 'type' | 'classification';
  rows: PortfolioTypeSplitRow[];
  projects: PortfolioProjectRef[];
}

export interface PortfolioUpcomingGatesData extends PortfolioWidgetFrame {
  daysAhead: number;
  allMilestones: boolean;
  /** Overdue first, then by planned due day; the widget shows the first `topN`. */
  milestones: PortfolioMilestoneRef[];
  total: number;
  overdue: number;
}
