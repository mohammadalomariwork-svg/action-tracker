// WO-2026-15 DB-2 responses for specs: the Strategy dashboard as the catalogue draws it (every strategy widget "follows"
// the workspace), its data offering two workspaces, and each strategy widget's data when the chosen workspaces have no
// strategy (Q11: `noLinkedStrategy`). Generated from the DTOs and serialised with the API's JSON options (enum names,
// null properties left out) by the mock-audit `apishape` tool (Db2Fixtures.cs) — the JSON the API really sends. Do not
// edit api-fixtures-db2.json by hand; regenerate it.
import RAW from './api-fixtures-db2.json';
import { DashboardData, DashboardView, WidgetKey } from '../../models/dashboard-widget.model';
import { StrategyDashboard } from '../../core/models/dashboard-analytics.model';

export interface Db2Fixtures {
  /** The six strategy widgets, each `workspaceFilter: "follows"`. */
  viewStrategy: DashboardView;
  /** "Finance Office" and "HR Office" offered; the figures left out (a spec takes them from widget-test-data). */
  dataStrategyTwo: DashboardData;
  /** The same answer with every widget's Q11 data. */
  dataStrategyNone: DashboardData;
  /** Each strategy widget's Q11 data, by key. */
  noneByKey: Record<WidgetKey, unknown>;
  /** The strategy source with nothing in scope on an unlinked dashboard — no `noLinkedStrategy`, as before. */
  unlinkedEmpty: StrategyDashboard;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function db2(): Db2Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as Db2Fixtures;
}
