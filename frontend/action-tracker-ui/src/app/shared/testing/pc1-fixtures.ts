// WO-2026-15 PC-1 responses for specs: a project response (Active, Completed, Draft), its stats, and the dashboard's
// project rows — Completion worked out by the server's own rule (ProjectRules.TimeCompletion, a Mon–Fri calendar, as
// of `asOf`) beside Actions done. Generated from the DTOs and serialised with the API's JSON options (enum names,
// null properties left out) by the mock-audit `apishape` tool (Pc1Fixtures.cs) — the JSON the API really sends. Do
// not edit api-fixtures-pc1.json by hand; regenerate it.
import RAW from './api-fixtures-pc1.json';
import { ProjectResponse, ProjectStats } from '../../features/projects/models/project.models';
import { ProjectRowsData } from '../../models/dashboard-widget.model';

export interface Pc1Fixtures {
  /** The day the figures were worked out for (yyyy-MM-dd). */
  asOf: string;
  /** Active, 2026-11-02 … 2027-03-31: Completion 25 (27 of 108 working days). */
  projectActive: ProjectResponse;
  /** Completed: Completion 100. */
  projectCompleted: ProjectResponse;
  /** Draft: Completion 0. */
  projectDraft: ProjectResponse;
  /** Actions done (`progress`) 37.5 — `completionRate` 37.5 too (3 of 8 items Done). */
  stats: ProjectStats;
  /** PC-1 step 2: a Completed project with 4 of 5 items Done — `progress` 100 (the dashboards' figure), `completionRate` 80. */
  statsCompleted: ProjectStats;
  /** PC-1 step 2: no action items — `progress` 30 (the milestones' mean of 40 and 20), `completionRate` 0. */
  statsNoItems: ProjectStats;
  /** Student portal (Completion 56.3, Actions done 12.5), Wi-Fi survey (15.6 / 75.0), Badge printers (100 / 100). */
  rowsData: ProjectRowsData;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function pc1(): Pc1Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as Pc1Fixtures;
}
