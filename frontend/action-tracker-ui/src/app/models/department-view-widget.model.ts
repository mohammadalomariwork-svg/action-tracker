// WO-2026-12 W-2 — the data of the department view widgets (DepartmentViewWidgetDtos.cs): `portfolio.project-table`,
// `portfolio.baseline-vs-forecast`, `office.actions-list`. Every figure, flag, order and colour band is the server's
// (DepartmentViewRules over the F-6 row set); the client formats, pages and draws. "Actions done / plan" compares Actions
// done with the planned % (AM-11); Completion is a column of its own, never compared with plan.
// Dates are ISO strings (`yyyy-MM-dd` for the chart's range); null properties are left out by the API.

import { ActionStatusName } from '../core/models/action-item.model';
import { PortfolioProjectRef, PortfolioWidgetFrame, RagName } from './portfolio-widget.model';

// ── portfolio.project-table ──────────────────────────────────────────────────

/** The table's columns (the `columns` setting's values), in the order chosen; code and name always show. */
export type ProjectTableColumn =
  | 'department' | 'type' | 'status' | 'rag' | 'pm' | 'doneVsPlan' | 'completion' | 'nextMilestone' | 'due'
  | 'variance' | 'openActions' | 'lastUpdate';

/** The server's order (the `sortBy` setting's values, DepartmentViewRules.Sort*). */
export type ProjectTableSort = 'rag' | 'variance' | 'plannedEnd' | 'lastUpdate' | 'code' | 'name';

/** A project of the table: as W-1 lists it, except that a Draft or Pending Approval project has no RAG (`''`). */
export interface ProjectTableProjectRef extends Omit<PortfolioProjectRef, 'rag'> {
  rag: RagName | '';
}

/** The project's next open milestone (PortfolioNextMilestone). */
export interface PortfolioNextMilestone {
  id: string;
  code: string;
  name: string;
  plannedDueDate: string;
  /** PortfolioRules.Forecast* and its words. */
  forecast: string;
  forecastLabel: string;
  varianceWorkingDays?: number | null;
  isGate: boolean;
  isKeyMilestone: boolean;
}

export interface ProjectTableRow {
  project: ProjectTableProjectRef;
  /** `ProjectStatus` (1 Draft … 6 Cancelled). */
  status: number;
  projectManagerName: string;
  /** Completion (ProjectRules.TimeCompletion): time passed, its own column — never compared with plan (AM-11). */
  timeCompletion: number;
  nextMilestone?: PortfolioNextMilestone | null;
  /** All the project's items (not only office actions): open and overdue — the drill-down's `projectId` lists. */
  actionsOpen: number;
  actionsOverdue: number;
  lastStatusUpdateAt?: string | null;
  daysSinceStatusUpdate?: number | null;
  isStale: boolean;
}

export interface ProjectTableData extends PortfolioWidgetFrame {
  columns: ProjectTableColumn[];
  sortBy: ProjectTableSort;
  includeNotStarted: boolean;
  pageSize: number;
  /** Every row in the server's order; the widget pages through them, the export takes them all. */
  rows: ProjectTableRow[];
  total: number;
}

// ── portfolio.baseline-vs-forecast ───────────────────────────────────────────

export interface BaselineForecastRow {
  project: PortfolioProjectRef;
  /** Missing without a baseline ("no baseline" in words). */
  baselineStartDate?: string | null;
  baselineEndDate?: string | null;
  /** The forecast: the current planned start and end. */
  plannedStartDate: string;
  plannedEndDate: string;
  hasBaseline: boolean;
  /** The forecast finish is a later day than the baseline end: the part after it is marked. */
  pastBaseline: boolean;
  /** Whether each bar has a day inside the chart's months (a bar outside them is said in words). */
  baselineInRange: boolean;
  forecastInRange: boolean;
}

export interface BaselineForecastData extends PortfolioWidgetFrame {
  monthsBack: number;
  monthsAhead: number;
  /** The months drawn: the first day of the first month … the last day of the last (`yyyy-MM-dd`). */
  rangeFrom: string;
  rangeTo: string;
  /** The first `topN` projects, the most working days behind first. */
  rows: BaselineForecastRow[];
  total: number;
  pastBaselineCount: number;
  withoutBaseline: number;
  /** Every project counted, in the rows' order ("View all"). */
  projects: PortfolioProjectRef[];
}

// ── office.actions-list ──────────────────────────────────────────────────────

export interface OfficeActionListRow {
  id: string;
  actionId: string;
  title: string;
  /** The first assignee by name; `otherOwners` more ("+N"). Missing when nobody is assigned. */
  ownerName?: string | null;
  otherOwners: number;
  dueDate: string;
  status: ActionStatusName;
  statusLabel: string;
  isOverdue: boolean;
  daysOverdue: number;
  projectId?: string | null;
  projectName?: string | null;
  departmentKey?: string | null;
  departmentName?: string | null;
}

export interface OfficeActionsListData extends PortfolioWidgetFrame {
  /** The `topN` most urgent: most days overdue first, then the earliest planned end. */
  rows: OfficeActionListRow[];
  /** Every open office action of the scope (= `portfolio.stats`' "Office actions open" tile) and the overdue ones. */
  total: number;
  overdue: number;
}
