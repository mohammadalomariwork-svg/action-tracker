// WO-2026-12 W-7 responses for specs: one office of two projects (one with a gate, one with a key milestone), a dashboard of
// portfolio.stats and the three roadmap widgets, its live data, and the scenario's answers without moves and with two (the
// first project's planned end, the gate's due day). Written from the real API's answers by a temporary integration test
// (W7FixtureWriter, the scratch copy of the W-7 session) — the JSON the API really sends, dates as they were that day. The
// office's calendar is Monday–Friday with a holiday (`holiday`); the gate is due on a Sunday in the live plan (a date from
// before the working-day rule). Do not edit api-fixtures-w7.json by hand; regenerate it.
import RAW from './api-fixtures-w7.json';
import { DashboardData, DashboardView } from '../../models/dashboard-widget.model';
import { RoadmapScenarioAnswer } from '../../models/roadmap-widget.model';

export interface W7Fixtures {
  office: string;
  /** A weekday off in the office's calendar (yyyy-MM-dd). */
  holiday: string;
  ids: { dashboard: string; p1: string; p2: string; g1: string; k2: string; stats: string; gantt: string; load: string; watch: string };
  /** The days of the `moved` answer's two moves. */
  moves: { p1End: string; g1Due: string };
  dashboard: DashboardView;
  live: DashboardData;
  /** The scenario's first answer: no moves (the live figures, plus the calendars). */
  start: RoadmapScenarioAnswer;
  /** The first project's end and the gate moved. */
  moved: RoadmapScenarioAnswer;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function w7(): W7Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as W7Fixtures;
}
