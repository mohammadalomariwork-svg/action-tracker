// WO-2026-15 DB-3 responses for specs: one dashboard (Action Items, five widgets of mixed widths) in its standard order —
// the answer of GET /dashboards/{id} and of DELETE …/my-layout, no `ownOrder` — and in a user's own order — the answer
// of PUT …/my-layout (`ownOrder: true`, each widget keeping its standard `sortOrder`) — with their data answers (figures
// left out: a spec takes them from widget-test-data) and the PUT body for that order; and (Q9) a workspace with a strategic
// project approver chain for someone who manages its settings and someone who does not, with the reorder body after
// the third approver is dragged first; three sub-items of API_ACTION_ITEMS[0] (open, locked, reordered, reorder body);
// a strategic plan's approver chain with the Manage Approvers Save body after the third is dragged first. Generated from the DTOs and
// serialised with the API's JSON options (enum names, null properties left out) by the mock-audit `apishape` tool
// (Db3Fixtures.cs) — the JSON the API really sends. Do not edit api-fixtures-db3.json by hand; regenerate it.
import RAW from './api-fixtures-db3.json';
import { DashboardData, DashboardView } from '../../models/dashboard-widget.model';
import { Workspace } from '../../features/workspaces/models/workspace.model';
import { ActionItemSubItemList } from '../../models/action-item-sub-item.model';
import { StrategicPlanApprover } from '../../models/strategic-plan-workflow.model';

export interface Db3Fixtures {
  /** Stats (whole row), Status (a third) + Priority (two thirds), Due (two thirds) + Age (a third). */
  viewStandard: DashboardView;
  /** Age, Due, Stats first (as saved), then Status, Priority (the rest in the standard order); `ownOrder: true`. */
  viewOwn: DashboardView;
  dataStandard: DashboardData;
  dataOwn: DashboardData;
  /** The PUT body for `viewOwn`'s order. */
  layoutBody: { widgetIds: string[] };
  /** Finance Office with three approvers (Amna, Badr, Dana); `canManageSettings` true / false. */
  workspaceApproversManaged: Workspace;
  workspaceApproversReadOnly: Workspace;
  /** PUT …/strategic-project-approvers/reorder after Dana is dragged first. */
  approversReorderBody: { userIds: string[] };
  /** Collect the figures, Draft the note, Send for review — the parent open / closed; the answer after the third goes first. */
  subItemsOpen: ActionItemSubItemList;
  subItemsLocked: ActionItemSubItemList;
  subItemsReordered: ActionItemSubItemList;
  /** PUT …/sub-items/reorder after Send for review is dragged first. */
  subItemsReorderBody: { subItemIds: string[] };
  planId: string;
  /** Fatima, Hessa, Khalid (levels 1–3). */
  planApprovers: StrategicPlanApprover[];
  /** PUT /strategic-plans/{id}/approvers after Khalid is dragged first. */
  planApproversSaveBody: { approvers: { userId: string; order: number }[] };
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function db3(): Db3Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as Db3Fixtures;
}
