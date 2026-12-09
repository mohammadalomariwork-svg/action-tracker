// WO-2026-12 F-8 step 2 responses for specs: the viewer's dashboards with their context settings, the context block of
// a data answer in each of its states, and the builder's detail and dashboard list with drill targets. Generated from
// the DTOs and serialised with the API's JSON options (enum names, UTC dates, null properties left out) by the
// mock-audit `apishape` tool (F8Fixtures.cs) — the JSON the API really sends. Do not edit api-fixtures-f8.json by
// hand; regenerate it.
import RAW from './api-fixtures-f8.json';
import { DashboardDetail, DashboardSummary } from '../../models/dashboard-admin.model';
import {
  DashboardData, DashboardDataContext, DashboardView, DashboardWorkspaceOption,
} from '../../models/dashboard-widget.model';

export interface F8Fixtures {
  /** All four filter-bar controls, A3; drills: department → viewDepartment, project → viewProject, tracker → viewTracker. */
  viewPortfolio: DashboardView;
  /** Requires a department; tabs and period; project → viewProject, tracker → viewTracker. */
  viewDepartment: DashboardView;
  /** Requires a project; RAG only; tracker → viewTracker. */
  viewProject: DashboardView;
  /** Period only, no drill targets. */
  viewTracker: DashboardView;
  /** A system dashboard without context settings (no `context`). */
  viewPlain: DashboardView;
  /** Office ready, tabs Academic <Affairs> (a1), Finance (a2), Other (named after the office), this quarter. */
  contextReady: DashboardDataContext;
  contextPinned: DashboardDataContext;
  contextDepartment: DashboardDataContext;
  contextOther: DashboardDataContext;
  /** Asked for a department that is not one of the tabs (unknown or hidden: the same answer). */
  contextDepartmentUnavailable: DashboardDataContext;
  /** Department a1 and project PRJ-2026-071 applied. */
  contextProject: DashboardDataContext;
  contextProjectUnavailable: DashboardDataContext;
  contextMissingDepartment: DashboardDataContext;
  contextMissingDepartmentUnavailable: DashboardDataContext;
  /** Missing a project; the picker lists three (the last without department or RAG). */
  contextMissingProject: DashboardDataContext;
  /** Missing a project under RAG Red; nothing to pick. */
  contextMissingProjectNone: DashboardDataContext;
  /** 2026-01-01..2026-06-30, Strategic, Amber. */
  contextFiltered: DashboardDataContext;
  contextChooseWorkspace: DashboardDataContext;
  contextChooseWorkspaceMissing: DashboardDataContext;
  contextWorkspaceUnavailable: DashboardDataContext;
  contextNoWorkspace: DashboardDataContext;
  /** Ready, but the office has no org unit: no tabs, and the server's sentence. */
  contextNoOrgUnit: DashboardDataContext;
  /** The office (…0001) and Digital Services (…0002). */
  workspaces: DashboardWorkspaceOption[];
  dataPortfolio: DashboardData;
  /** viewDepartment opened without a department: every widget carries the note, nothing computed. */
  dataMissing: DashboardData;
  /** Every dashboard as the builder lists them: incl. a deleted "Old roadmap" (d5) and a switched-off "Draft roadmap" (d6). */
  adminList: DashboardSummary[];
  /** Office portfolio with every setting on, A3, all four targets (roadmap = the deleted d5). */
  detailContext: DashboardDetail;
  /** Office portfolio with the defaults. */
  detailDefault: DashboardDetail;
  /** A system dashboard (Action Items) with the defaults. */
  detailSystem: DashboardDetail;
}

/** A fresh deep copy for each spec. */
export function f8(): F8Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as F8Fixtures;
}
