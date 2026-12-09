// WO-2026-12 W-3 responses for specs: the seven project drill-down widgets' data for one project of one office
// (Digital Services' ERP project, Red; five milestones — one done, one overdue gate, one key at risk, one added after
// approval, the General one; two pending decisions; a risk register of two risks and an issue; a submitted status
// update), the "vs plan" figures worked out by the server's own rule (PortfolioWidgetRules.DoneVsPlan — Actions done
// against the planned %, AM-11). Generated from the DTOs and serialised with the API's JSON options (null properties left
// out) by the scratch `w3shape` tool (W3Fixtures.cs, the apishape guard on Program.cs's JSON options) — the JSON the API
// really sends. Do not edit api-fixtures-w3.json by hand; regenerate it.
import RAW from './api-fixtures-w3.json';
import {
  ProjectDecisionsWidgetData, ProjectHeaderWidgetData, ProjectLatestStatusData, ProjectMilestonesWidgetData,
  ProjectProgressHistoryData, ProjectRisksIssuesData, ProjectStatsWidgetData,
} from '../../models/project-widget.model';

export interface W3Fixtures {
  /** The day the figures are for (yyyy-MM-dd). */
  asOf: string;
  /** The ERP project: objective, baseline end 15 Mar, 12 working days behind, last update 7 days ago, every button allowed. */
  header: ProjectHeaderWidgetData;
  /** The Wi-Fi project (Amber): no objective, no baseline, no update, stale 23 days, no button but "Open full project plan". */
  headerStale: ProjectHeaderWidgetData;
  /** No project in the context: "Choose a project." */
  headerChoose: ProjectHeaderWidgetData;
  /** A project that is not the viewer's (hidden = unknown): one sentence, no name. */
  headerUnavailable: ProjectHeaderWidgetData;
  /** The office is not chosen: the office's sentence, no project state. */
  headerNotReady: ProjectHeaderWidgetData;
  /** Every tile: Actions done 30 vs plan 55 (−25), Completion 62.5, 5 milestones (1 done, 1 late, 1 at risk). */
  stats: ProjectStatsWidgetData;
  /** A Completed project: no RAG, no plan, its actual end 3 working days late. */
  statsCompleted: ProjectStatsWidgetData;
  /** The five milestones with the phase column. */
  milestones: ProjectMilestonesWidgetData;
  /** Gates and key milestones only (the overdue gate and the key one), no phase column. */
  milestonesKeyOnly: ProjectMilestonesWidgetData;
  /** Eight weeks: one missing at each end of the record, five recorded, the live week; history starts 1 Nov. */
  history: ProjectProgressHistoryData;
  /** No week recorded yet: only the live week (no baseline: no plan); history starts this week. */
  historyEmpty: ProjectProgressHistoryData;
  /** The ERP project's two: DEC-001 old and overdue, the caller's, decidable; DEC-002 someone else's. */
  decisions: ProjectDecisionsWidgetData;
  /** No project chosen: the office's three, with a project column. */
  decisionsAcross: ProjectDecisionsWidgetData;
  /** The Wi-Fi project: none. */
  decisionsNone: ProjectDecisionsWidgetData;
  /** An issue (Critical 20, with mitigation) and two risks (High 12 overdue, Medium 8). */
  risks: ProjectRisksIssuesData;
  /** None. */
  risksNone: ProjectRisksIssuesData;
  /** The last submitted update (texts with markup characters, six lines done), requested two days before. */
  latest: ProjectLatestStatusData;
  /** No submitted update, stale 23 days, never requested. */
  latestNone: ProjectLatestStatusData;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function w3(): W3Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as W3Fixtures;
}
