// WO-2026-12 W-4 — the data of the office action tracker widgets (OfficeTrackerWidgetDtos.cs): `office.actions-stats`,
// `office.actions-tracker`, `office.actions-by-owner`, `office.actions-by-source`, `office.actions-closed-per-week`.
// Office actions are the server's (IOfficeScopeService, AM-2 / AM-9); every figure is worked out there with the F-5 /
// D-5 rules, and every list behind a figure is the widget's /items — the action-item list with `createdByOfficeOf`.
// Dates are ISO strings; null properties are left out by the API.

import { ActionSourceName } from '../core/models/action-item.model';
import { PortfolioWidgetFrame } from './portfolio-widget.model';

// ── office.actions-stats ─────────────────────────────────────────────────────

/** The tiles (the `tiles` setting's values, OfficeTrackerRules.Tile*), in the order chosen. */
export type OfficeStatsTile = 'open' | 'overdue' | 'dueThisWeek' | 'onTime' | 'daysToClose' | 'extensions';

export interface OfficeActionsStatsData extends PortfolioWidgetFrame {
  tiles: OfficeStatsTile[];
  periodDays: number;
  periodStart: string;
  onTimeTarget: number;
  daysTarget: number;
  open: number;
  overdue: number;
  /** Overdue as a share of open (1 decimal); missing without open actions. */
  overduePercent?: number | null;
  dueThisWeek: number;
  closedOnTime: number;
  closedLate: number;
  onTimePercent?: number | null;
  /** Missing when nothing was judged in the period. */
  onTimeMeetsTarget?: boolean | null;
  daysToCloseCount: number;
  averageDaysToClose?: number | null;
  daysMeetsTarget?: boolean | null;
  extensionRequests: number;
  /** The first actual end judged on time or late; missing = every one is. */
  judgedFrom?: string | null;
}

// ── office.actions-by-owner ──────────────────────────────────────────────────

export interface OfficeActionOwnerRow {
  userId: string;
  name: string;
  /** The department holding most of the owner's open office actions; `otherDepartments` more hold some. */
  departmentKey?: string | null;
  departmentName?: string | null;
  otherDepartments: number;
  open: number;
  overdue: number;
}

export interface OfficeActionsByOwnerData extends PortfolioWidgetFrame {
  topN: number;
  owners: OfficeActionOwnerRow[];
  ownerCount: number;
  /** The open office actions, each once however many owners it has. */
  openActions: number;
  maxOpen: number;
}

// ── office.actions-by-source ─────────────────────────────────────────────────

export type OfficeSourceCount = 'open' | 'period';

export interface OfficeActionSourceBar {
  source: ActionSourceName;
  sourceCode: number;
  label: string;
  count: number;
}

export interface OfficeActionsBySourceData extends PortfolioWidgetFrame {
  count: OfficeSourceCount;
  periodDays: number;
  periodStart: string;
  /** Meeting, E-mail, Manual, Project milestone — always all four. */
  bars: OfficeActionSourceBar[];
  total: number;
}

// ── office.actions-closed-per-week ───────────────────────────────────────────

export interface OfficeActionWeekRow {
  /** Monday and Sunday of the week; the last row is the current week. */
  weekStart: string;
  weekEnd: string;
  isCurrent: boolean;
  onTime: number;
  late: number;
  /** Closed before actual dates were recorded reliably: counted, not judged. */
  notJudged: number;
}

export interface OfficeActionsClosedPerWeekData extends PortfolioWidgetFrame {
  weeks: number;
  /** Oldest week first. */
  rows: OfficeActionWeekRow[];
  onTime: number;
  late: number;
  notJudged: number;
  judgedFrom?: string | null;
}

// ── office.actions-tracker ───────────────────────────────────────────────────

export type OfficeTrackerView = 'table' | 'board' | 'owner';

/** The table's columns (the `columns` setting's values), in the order chosen; the action's title always shows. */
export type OfficeTrackerColumn =
  | 'id' | 'department' | 'owner' | 'source' | 'priority' | 'assigned' | 'due' | 'daysOverdue' | 'status' | 'lastUpdate'
  | 'project';

export interface OfficeTrackerOwnerOption {
  userId: string;
  name: string;
  open: number;
}

/** What a row shows that the action-item list does not carry. */
export interface OfficeTrackerItemFacts {
  id: string;
  departmentKey?: string | null;
  departmentName?: string | null;
  daysOverdue: number;
  lastUpdateAt?: string | null;
  hasExtensionRequest: boolean;
}

export interface OfficeActionsTrackerData extends PortfolioWidgetFrame {
  defaultView: OfficeTrackerView;
  columns: OfficeTrackerColumn[];
  pageSize: number;
  showNewAction: boolean;
  showExport: boolean;
  /** Every office action (any status), the open and the overdue ones. */
  total: number;
  open: number;
  overdue: number;
  owners: OfficeTrackerOwnerOption[];
  items: OfficeTrackerItemFacts[];
}
