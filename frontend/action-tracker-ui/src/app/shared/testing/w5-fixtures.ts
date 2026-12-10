// WO-2026-12 W-5 responses for specs: the roadmap widgets' data for one small office (Digital Services, Finance and
// "Other"), the flags, slack and order worked out by the server's own rules (RoadmapRules, DependencyRules). Generated from
// the DTOs and serialised with the API's JSON options (null properties left out) by the mock-audit `apishape` tool
// (W5Fixtures.cs) — the JSON the API really sends. Do not edit api-fixtures-w5.json by hand; regenerate it.
import RAW from './api-fixtures-w5.json';
import { RoadmapGanttData, RoadmapLoadData, RoadmapWatchListData } from '../../models/roadmap-widget.model';

export interface W5Fixtures {
  /** The day the figures are for (yyyy-MM-dd). */
  asOf: string;
  /**
   * Six projects over Oct 2026 – Dec 2027 by department (Digital Services 3 — one On Hold —, Finance 2 — one wholly after the
   * months drawn —, "Other" 1 without a baseline), every switch on: three dependencies (room; a conflict; inside one project)
   * and a freeze and an information period.
   */
  gantt: RoadmapGanttData;
  /** The same projects at the year zoom, no grouping, every switch off. */
  ganttPlain: RoadmapGanttData;
  /** No project under way. */
  ganttNone: RoadmapGanttData;
  /** ChooseWorkspace: no rows, the sentence only. */
  ganttChoose: RoadmapGanttData;
  /** Dec 2026 – May 2027, threshold 1: January a peak in both departments (2 each), 6 gates and key milestones. */
  load: RoadmapLoadData;
  /** No project under way: no rows, the system's threshold. */
  loadNone: RoadmapLoadData;
  /** 6 of 7 findings: a gate in a freeze and a conflict (high), then department load, a gate cluster and two peak months. */
  watch: RoadmapWatchListData;
  /** Every rule on, nothing found. */
  watchNone: RoadmapWatchListData;
  /** ChooseWorkspace. */
  watchChoose: RoadmapWatchListData;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function w5(): W5Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as W5Fixtures;
}
