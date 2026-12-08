// WO-2026-12 F-6 step 2 responses for specs: health thresholds, office staff, org-unit options, a project's owning
// org unit, the dashboard pin and the widget setting types. Generated from the DTOs and serialised with the API's
// JSON options (enum names, UTC dates, null properties left out) by the mock-audit `apishape` tool (F6Fixtures.cs)
// — the JSON the API really sends. Do not edit api-fixtures-f6.json by hand; regenerate it.
import RAW from './api-fixtures-f6.json';
import { WorkspaceHealthThresholds, WorkspaceOfficeStaff } from '../../models/workspace-office.model';
import { ProjectOrgUnitOption } from '../../models/project-org-unit-option.model';
import { ProjectResponse } from '../../features/projects/models/project.models';
import { DashboardDetail, DashboardWorkspaceView, WidgetCatalogItem } from '../../models/dashboard-admin.model';
import { Workspace } from '../../features/workspaces/models/workspace.model';
import { ProjectPeople } from '../../models/project-people.model';

export interface F6Fixtures {
  /** Own pair 3 / 12 (system 1 / 10). */
  thresholdsOwn: WorkspaceHealthThresholds;
  /** No pair of its own: the system defaults 1 / 10. */
  thresholdsDefaults: WorkspaceHealthThresholds;
  /** Own pair 0 / 1 — the lowest the rules accept. */
  thresholdsZero: WorkspaceHealthThresholds;
  /** Counting (u-chief), no longer an admin or member (u-left), inactive account (u-gone, no e-mail, no adder). */
  officeStaff: WorkspaceOfficeStaff[];
  /** What POST office-staff answers for u-member. */
  staffAdded: WorkspaceOfficeStaff;
  /** Four live units in tree order, levels 1, 2, 2, 3 (the last without a code). */
  orgUnits: ProjectOrgUnitOption[];
  /** Owned by Digital Services (orgUnits[2]). */
  projectOwned: ProjectResponse;
  /** An owner id without a name: the unit was removed. */
  projectOwnerRemoved: ProjectResponse;
  projectNoOwner: ProjectResponse;
  dashboardPinned: DashboardDetail;
  dashboardHiddenPin: DashboardDetail;
  dashboardNoPin: DashboardDetail;
  systemDashboard: DashboardDetail;
  /** Two workspaces a builder could pin (the first is the pinned one). */
  workspaceOptions: DashboardWorkspaceView[];
  /** A catalogue entry with one setting of each type: topN (integer), showDone, groupBy, columns. */
  settingsEntry: WidgetCatalogItem;
  /** GET /workspaces/:id for one of its admins: one admin (u-admin), two members (u-member, u-chief), canManageSettings. */
  workspaceManaged: Workspace;
  /** The same workspace for someone who sees it but may not manage it (canManageSettings false). */
  workspaceReadOnly: Workspace;
  /** GET /projects/:id/people of projectOwned: lead PM u-lead, one sponsor (u-sponsor). */
  projectPeople: ProjectPeople;
}

/** A fresh deep copy for each spec. */
export function f6(): F6Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as F6Fixtures;
}
