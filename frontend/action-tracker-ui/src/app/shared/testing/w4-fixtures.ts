// WO-2026-12 W-4 responses for specs: the office action tracker widgets' data for one small office (Digital Services,
// Finance and "Other"), every derived figure worked out by the server's own rules (OfficeTrackerRules,
// StaffPerformanceRules, PortfolioWidgetRules), and the tracker's list rows as /items sends them (ActionItemResponseDto).
// Generated from the DTOs and serialised with the API's JSON options (null properties left out) by the mock-audit
// `apishape` tool (W4Fixtures.cs) — the JSON the API really sends. Do not edit api-fixtures-w4.json by hand; regenerate it.
import RAW from './api-fixtures-w4.json';
import { PagedResult } from '../../core/models/api-response.model';
import { ActionItem } from '../../core/models/action-item.model';
import {
  OfficeActionsByOwnerData, OfficeActionsBySourceData, OfficeActionsClosedPerWeekData, OfficeActionsStatsData,
  OfficeActionsTrackerData,
} from '../../models/office-tracker-widget.model';

export interface W4Fixtures {
  /** The day the figures are for (yyyy-MM-dd). */
  asOf: string;
  /** Every tile: 6 open, 2 overdue (33.3%), 1 due this week, 3 of 4 on time (75%, below the 80% target), 11.5 days (target 14 met), 1 extension; judged from Nov 24. */
  stats: OfficeActionsStatsData;
  /** Tiles "onTime", "overdue" in that order; nothing judged in the period. */
  statsChosen: OfficeActionsStatsData;
  /** ChooseWorkspace: the sentence only. */
  statsChoose: OfficeActionsStatsData;
  /** Top 2 of 3 owners: Mariam <Al Ali> (3 open, 1 overdue, Digital Services +1), Sara Khan (2, 1, Finance); 5 open actions. */
  byOwner: OfficeActionsByOwnerData;
  /** No open office action. */
  byOwnerNone: OfficeActionsByOwnerData;
  /** Open only: Meeting 2, E-mail 1, Manual 3, Project milestone 0. */
  bySource: OfficeActionsBySourceData;
  /** All created in the last 90 days: 4, 2, 5, 1. */
  bySourcePeriod: OfficeActionsBySourceData;
  /** 4 weeks, Nov 16 … the current week of Dec 7: (1 on time, 1 not judged), (2, 1 late), none, (1, 1 late). */
  closedPerWeek: OfficeActionsClosedPerWeekData;
  /** Table view, every column, 2 rows a page, New action and Export shown; facts of the 4 items. */
  tracker: OfficeActionsTrackerData;
  /** Board view, columns status and owner, no New action, no Export. */
  trackerBoard: OfficeActionsTrackerData;
  /** ChooseWorkspace: the sentence only. */
  trackerChoose: OfficeActionsTrackerData;
  /** /items page 1 of 2 (2 a page): the shared In Progress item (Mariam and Sara), the To Do item (Sara). */
  page1: PagedResult<ActionItem>;
  /** /items page 2: the Overdue item (Mariam), the Done item (unassigned). */
  page2: PagedResult<ActionItem>;
  /** /items with 100 a page: all four. */
  all: PagedResult<ActionItem>;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function w4(): W4Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as W4Fixtures;
}
