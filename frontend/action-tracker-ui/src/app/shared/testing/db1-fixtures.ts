// WO-2026-15 DB-1 responses for specs: a viewer's dashboards whose widgets say how they follow a chosen workspace (taken
// from WidgetCatalog itself) and data answers offering two, one and no workspaces. Generated from the DTOs and
// serialised with the API's JSON options (enum names, null properties left out) by the mock-audit `apishape` tool
// (Db1Fixtures.cs) — the JSON the API really sends. Do not edit api-fixtures-db1.json by hand; regenerate it.
import RAW from './api-fixtures-db1.json';
import { DashboardData, DashboardView, DashboardWorkspaceOption } from '../../models/dashboard-widget.model';

export interface Db1Fixtures {
  /** actions.stats (follows), actions.by-priority (follows), strategy.stats (partly), strategy.kpi-health (none). */
  viewMixed: DashboardView;
  /** actions.stats and actions.by-priority — both follow. */
  viewActions: DashboardView;
  /** strategy.stats and strategy.kpi-health — a dashboard that offers no workspace. */
  viewStrategy: DashboardView;
  /** "Finance Office" (…001), "Research <Office>" (…002). */
  workspacesTwo: DashboardWorkspaceOption[];
  workspacesOne: DashboardWorkspaceOption[];
  /** The figures are left out (no `data`): a spec takes them from widget-test-data by key. */
  dataMixedTwo: DashboardData;
  dataMixedOne: DashboardData;
  dataActionsTwo: DashboardData;
  dataActionsOne: DashboardData;
  dataStrategy: DashboardData;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function db1(): Db1Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as Db1Fixtures;
}
