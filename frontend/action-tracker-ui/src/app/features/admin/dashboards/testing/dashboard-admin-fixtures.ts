// Dashboards Management responses for specs (WO-2026-11 D-4), generated from the DTOs and serialised with the
// API's JSON options (enum names, UTC dates, null properties left out) by the mock-audit `apishape` tool
// (D4Fixtures.cs) — the JSON the API really sends. Do not edit api-fixtures-d4.json by hand; regenerate it.
import RAW from './api-fixtures-d4.json';
import {
  DashboardDetail, DashboardPreview, DashboardSummary, UserGroupDetail, UserGroupSummary, WidgetCatalogItem,
} from '../../../../models/dashboard-admin.model';

export interface D4Fixtures {
  catalog: WidgetCatalogItem[];
  summaries: DashboardSummary[];
  deletedSummary: DashboardSummary;
  detail: DashboardDetail;
  systemDetail: DashboardDetail;
  preview: DashboardPreview;
  groups: UserGroupSummary[];
  groupDetail: UserGroupDetail;
}

/** A fresh deep copy for each spec. */
export function d4(): D4Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as D4Fixtures;
}
