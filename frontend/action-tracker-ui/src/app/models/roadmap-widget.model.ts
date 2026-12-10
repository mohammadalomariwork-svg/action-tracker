// WO-2026-12 W-5 — the data of the portfolio roadmap widgets (RoadmapWidgetDtos.cs): `roadmap.gantt`,
// `roadmap.load-by-month`, `roadmap.watch-list`. Every figure, flag, group, slack and finding is the server's (RoadmapRules,
// PortfolioRules, DependencyRules over the F-6 row set); the client draws the bars with the project Gantt's layout helper and
// composes the watch-list's sentences. The bar fill is Actions done (AM-11). A dependency is listed only when both its ends
// are rows of the roadmap, so an end the viewer cannot see is never in this data.
// Dates are ISO strings (`yyyy-MM-dd` for days and months); null properties are left out by the API.

import { PlanningPeriodKind } from './planning-period.model';
import { PortfolioMilestoneRef, PortfolioProjectRef, PortfolioWidgetFrame } from './portfolio-widget.model';
import type { WidgetData } from './dashboard-widget.model';
import type { WorkspaceCalendar } from './work-calendar.model';

// ── roadmap.gantt ────────────────────────────────────────────────────────────

/** The time axis (the `zoom` setting): months over weeks, quarters over months, years over quarters. */
export type RoadmapZoom = 'month' | 'quarter' | 'year';

/** The `groupBy` setting. */
export type RoadmapGroupBy = 'department' | 'type' | 'workspace' | 'none';

/** A gate or key milestone marked on a project's bar. */
export interface RoadmapMilestoneMark {
  id: string;
  code: string;
  name: string;
  plannedDueDate: string;
  isGate: boolean;
  isKeyMilestone: boolean;
  forecast?: string | null;
  forecastLabel?: string | null;
}

export interface RoadmapRow {
  project: PortfolioProjectRef;
  /** The bar: the planned start to the current planned end. */
  plannedStartDate: string;
  plannedEndDate: string;
  /** The baseline line; the dates are left out without a baseline or while it is not shown. */
  hasBaseline: boolean;
  baselineStartDate?: string | null;
  baselineEndDate?: string | null;
  /** The bar reaches into the months drawn. */
  inRange: boolean;
  milestones: RoadmapMilestoneMark[];
}

/** "N projects · xG yA zR", collapsible. */
export interface RoadmapGroup {
  /** `department:<key>`, `type:<n>`, `workspace:<id>` or `all`. */
  key: string;
  label: string;
  /** A department group's tab key (a unit id, or `other`). */
  departmentKey?: string | null;
  count: number;
  green: number;
  amber: number;
  red: number;
  rows: RoadmapRow[];
}

export interface RoadmapDependencyEnd {
  projectId: string;
  projectCode: string;
  projectName: string;
  milestoneId?: string | null;
  milestoneCode?: string | null;
  milestoneName?: string | null;
  /** The predecessor's planned finish or the successor's planned start (DependencyRules). */
  date: string;
}

export interface RoadmapDependency {
  id: string;
  predecessor: RoadmapDependencyEnd;
  successor: RoadmapDependencyEnd;
  /** Working days of the successor's workspace calendar between the two days. */
  slackWorkingDays: number;
  /** Negative slack: the successor is planned to start on or before the predecessor's day. */
  isConflict: boolean;
}

export interface RoadmapPeriod {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  kind: PlanningPeriodKind;
}

export interface RoadmapGanttData extends PortfolioWidgetFrame {
  zoom: RoadmapZoom;
  groupBy: RoadmapGroupBy;
  showBaseline: boolean;
  showGates: boolean;
  showDependencies: boolean;
  showPeriods: boolean;
  monthsBack: number;
  monthsAhead: number;
  /** The months drawn, both days inclusive. */
  rangeFrom: string;
  rangeTo: string;
  groups: RoadmapGroup[];
  total: number;
  dependencies: RoadmapDependency[];
  periods: RoadmapPeriod[];
  /** WO-2026-12 W-7: only in a scenario's answer (left out of every other one). */
  scenario?: RoadmapScenarioBlock | null;
}

// ── WO-2026-12 W-7: scenario mode on roadmap.gantt ───────────────────────────
// POST /api/dashboards/{id}/widgets/{widgetId}/scenario (RoadmapScenarioDtos.cs): the roadmap widgets' data as if the moves
// were made. Nothing is saved and no live plan changes; the answer is never cached (no-store).

/** One move: a project's planned end, or a gate's or key milestone's planned due day (its start moves with it). */
export interface RoadmapScenarioMove {
  projectId?: string;
  milestoneId?: string;
  /** yyyy-MM-dd. The server places it on a working day of the project's calendar inside the months drawn. */
  newDate: string;
}

/** A move the server applied, with the day it placed it on. */
export interface RoadmapScenarioApplied {
  projectId?: string | null;
  milestoneId?: string | null;
  newDate: string;
  /** A milestone's start, moved by the same number of working days. */
  newStartDate?: string | null;
}

/** The calendar of the projects of one workspace, over the months drawn (the drags' working days). */
export interface RoadmapScenarioCalendar {
  projectIds: string[];
  calendar: WorkspaceCalendar;
}

export interface RoadmapScenarioBlock {
  applied: RoadmapScenarioApplied[];
  calendars: RoadmapScenarioCalendar[];
}

/** The answer: every roadmap widget shown on the dashboard, in its order, worked out with the moves. */
export interface RoadmapScenarioAnswer {
  dashboardId: string;
  widgetId: string;
  computedAt: string;
  widgets: WidgetData[];
}

// ── roadmap.load-by-month ────────────────────────────────────────────────────

export interface RoadmapLoadCell {
  /** The month's first day. */
  month: string;
  count: number;
  /** A load peak: more milestones than the threshold in the department in the month. */
  isOver: boolean;
  /** The milestones behind the figure (`count` = their number). */
  milestoneIds: string[];
}

export interface RoadmapLoadRow {
  /** The department tab's key (a unit id, or `other`); left out when the office has no org unit. */
  key?: string | null;
  name: string;
  isOther: boolean;
  cells: RoadmapLoadCell[];
  total: number;
}

export interface RoadmapLoadMonth {
  month: string;
  total: number;
  /** A peak month: at least one department over the threshold in it. */
  isOver: boolean;
  milestoneIds: string[];
}

export interface RoadmapLoadData extends PortfolioWidgetFrame {
  threshold: number;
  usesSystemThreshold: boolean;
  allMilestones: boolean;
  rangeFrom: string;
  rangeTo: string;
  months: RoadmapLoadMonth[];
  rows: RoadmapLoadRow[];
  total: number;
  /** Every milestone counted, by planned due day; each cell lists its own from here. */
  milestones: PortfolioMilestoneRef[];
}

// ── roadmap.watch-list ───────────────────────────────────────────────────────

/** The watch-list's fixed rules (the `rules` setting's values). */
export type RoadmapRule = 'peakMonth' | 'tightDependency' | 'gateCluster' | 'departmentLoad' | 'gateInFreeze';

/** A finding: structured — the sentence is composed here, from a template per rule. */
export interface RoadmapFinding {
  rule: RoadmapRule;
  severity: 'high' | 'watch';
  date: string;
  departmentKey?: string | null;
  departmentName?: string | null;
  /** The month, fortnight, quarter or freeze period covered. */
  from?: string | null;
  to?: string | null;
  count?: number | null;
  limit?: number | null;
  /** The records it names (rows of the roadmap), as every portfolio widget lists them. */
  projects: PortfolioProjectRef[];
  milestones: PortfolioMilestoneRef[];
  period?: RoadmapPeriod | null;
  dependency?: RoadmapDependency | null;
}

export interface RoadmapWatchListData extends PortfolioWidgetFrame {
  rules: RoadmapRule[];
  slackDays: number;
  maxProjects: number;
  threshold: number;
  usesSystemThreshold: boolean;
  maxFindings: number;
  horizonFrom: string;
  horizonTo: string;
  findings: RoadmapFinding[];
  /** Every finding of the rules on (more than `findings` when the maximum cut the list). */
  total: number;
}
