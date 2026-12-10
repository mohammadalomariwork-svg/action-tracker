import { ActionItemFilter } from '../../../core/models/action-item.model';
import { DashboardContextValues, ItemsMeasure, WidgetRef } from '../../../models/dashboard-widget.model';

/** Colour role for a badge or bar in a drill-down row. */
export type DrillTone = 'brand' | 'good' | 'warn' | 'bad' | 'neutral';

/**
 * A deeper level a row opens inside the drawer (WO-2026-11 D-5). `label` names what it lists
 * with its number ("5 milestones"); the level it opens lists exactly that many rows.
 */
export interface DrillNext {
  label: string;
  request: DrilldownRequest;
}

/** A pre-built row (projects, KPIs, objectives, milestones …). */
export interface DrillRow {
  /** Short code shown before the title, e.g. "PRJ-2026-004". */
  code?: string;
  title: string;
  subtitle?: string;
  badge?: string;
  badgeTone?: DrillTone;
  /** Right-aligned detail, e.g. a due date or a percentage. */
  meta?: string;
  metaTone?: DrillTone;
  /** 0–100; draws a progress bar under the title. */
  progress?: number | null;
  /**
   * WO-2026-15 PC-1: what the bar and the row's other figures mean, in words — shown under the bar and read as the
   * bar's label (a project: "Completion 40% · Actions done 25%").
   */
  progressLabel?: string;
  /** Where the row leads — its details page. Null: a row that only leads a level down (a person's figure). */
  link: unknown[] | null;
  /** WO-2026-12 W-1: the page's query, e.g. a project's Decisions view (`{ view: 'decisions' }`). */
  linkQuery?: Record<string, string>;
  /** WO-2026-11 D-5: a deeper level, opened inside the drawer. */
  next?: DrillNext;
}

type ActionFilter = Partial<Omit<ActionItemFilter, 'pageNumber' | 'pageSize' | 'sortBy' | 'sortDescending'>>;

interface DrillBase {
  title: string;
  subtitle?: string;
  /** WO-2026-11 D-5: the record the level is about, linked from its header (e.g. "Open this objective"). */
  headerLink?: { label: string; link: unknown[] };
  /**
   * Set by a widget of a stored dashboard (WO-2026-11 D-2): lists and deeper levels come from
   * GET /api/dashboards/{dashboardId}/widgets/{widgetId}/…, whose scope the server sets to the
   * widget's. A level opened from a row keeps its parent's. Unset: the caller's own lists
   * (GET /api/action-items, /my-actions) and no level that needs the widget.
   */
  widget?: WidgetRef;
}

/**
 * Action items are fetched page by page with server-side filters (there can
 * be thousands). `scope: 'mine'` lists the caller's own assignments.
 */
export interface ActionDrill extends DrillBase {
  kind: 'actions';
  scope: 'all' | 'mine';
  filter: ActionFilter;
  /** Optional link to a full page that shows the same list. */
  fullList?: { label: string; link: unknown[]; queryParams?: Record<string, string | number> };
  /** WO-2026-11 D-5: grouped by status (status, then planned end), with each group's count from the server. */
  groupByStatus?: boolean;
  /**
   * WO-2026-11 D-5: the items behind a staff figure (needs `widget`; the period is the one stored on it); since W-4 also
   * the office tracker's own measures.
   */
  measure?: ItemsMeasure;
  /**
   * WO-2026-12 W-1: dashboard context values of this list only, over the page's (a department row's figure lists that
   * department's items). Applies to a widget's route only.
   */
  context?: DashboardContextValues;
}

/** Everything else is small enough that the dashboard already holds the rows. */
export interface RowDrill extends DrillBase {
  kind: 'rows';
  rows: DrillRow[];
  emptyText?: string;
}

/** WO-2026-11 D-5: a project row's milestones, from the server under the widget's scope (needs `widget`). */
export interface MilestonesDrill extends DrillBase {
  kind: 'milestones';
  projectId: string;
}

/** WO-2026-11 D-5: the targets and actuals a KPI row counted (needs `widget`). */
export interface KpiDrill extends DrillBase {
  kind: 'kpi';
  kpiId: string;
}

/** WO-2026-11 D-5: an action item's sub-items (GET /api/action-items/{id}/sub-items). */
export interface SubItemsDrill extends DrillBase {
  kind: 'subitems';
  actionItemId: string;
}

export type DrilldownRequest = ActionDrill | RowDrill | MilestonesDrill | KpiDrill | SubItemsDrill;

/** What a dashboard drill opens (WO-2026-12 F-8). */
export type DashboardDrillTarget = 'department' | 'project' | 'tracker' | 'roadmap';

/**
 * WO-2026-12 F-8: a figure that opens a dashboard instead of the drawer — handled by the page
 * (`DashboardNavigator`), never by the drawer. A department opens the dashboard's department target with it, else
 * filters this dashboard; a project opens the project target with it, else the project page; tracker and roadmap open
 * their target (a widget offers them only when `DashboardNavigator.canOpen` says so). Each carries the workspace, the
 * period, the department and the project.
 */
export interface DashboardDrill {
  kind: 'dashboard';
  target: DashboardDrillTarget;
  /** A department tab's key (a unit id or `other`). */
  departmentId?: string;
  projectId?: string;
  widget?: WidgetRef;
}

/** What a widget asks for when a figure is selected: the drawer, or another dashboard. */
export type WidgetDrill = DrilldownRequest | DashboardDrill;

/** The levels that ask the server through the widget's scoped routes. */
export function needsWidget(request: DrilldownRequest): boolean {
  return request.kind === 'milestones' || request.kind === 'kpi' || (request.kind === 'actions' && !!request.measure);
}
