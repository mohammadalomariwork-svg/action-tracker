// Dashboards Management (WO-2026-11 D-1 API, D-4 screens): /api/admin/dashboards, /api/admin/user-groups and
// /api/dashboards/widget-catalog. Enums arrive as camelCase strings and the API leaves null properties out,
// so every value that can be null is optional here.

import {
  DashboardContextSettings, DashboardWorkspaceOption, WidgetKey, WidgetSettingField, WidgetSettingValues, WidgetWorkspaceFilter,
} from './dashboard-widget.model';

/** `DashboardTargetType` as the API sends it. */
export type DashboardTargetTypeName = 'role' | 'user' | 'group' | 'everyone';

/** `WidgetCategory` as the API sends it — the palette groups. */
export type WidgetCategoryName = 'strategy' | 'projects' | 'tasks' | 'staffPerformance' | 'risks' | 'portfolio' | 'officeActions'
  | 'project'   // WO-2026-12 W-3
  | 'roadmap';   // WO-2026-12 W-5

/** An assignment or audience row with the name of what it points at. */
export interface DashboardTargetView {
  targetType: DashboardTargetTypeName;
  targetId: string;
  name: string;
  email?: string | null;
  /** False = matches nobody now (role gone, user inactive, group deleted). */
  isAvailable: boolean;
  note?: string | null;
}

export interface DashboardWorkspaceView {
  workspaceId: string;
  title: string;
  /** False = archived. */
  isActive: boolean;
}

export interface DashboardWidgetAdmin {
  id: string;
  widgetKey: string;
  /** False = the key left the catalogue: shown to nobody, can only be removed. */
  inCatalog: boolean;
  category?: WidgetCategoryName | null;
  catalogTitle?: string | null;
  requiredPermission?: string | null;
  /** The administrator's title; missing = the catalogue's. */
  title?: string | null;
  colSpan: number;
  sortOrder: number;
  isVisible: boolean;
  settings: WidgetSettingValues;
  audience: DashboardTargetView[];
  workspaces: DashboardWorkspaceView[];
  /** Its links to workspaces the caller cannot see — counted, never named. */
  hiddenWorkspaceCount: number;
}

export interface DashboardSummary {
  id: string;
  name: string;
  description?: string | null;
  isSystem: boolean;
  systemKey?: string | null;
  isActive: boolean;
  isDeleted: boolean;
  sortOrder: number;
  widgetCount: number;
  roleCount: number;
  userCount: number;
  groupCount: number;
  isForEveryone: boolean;
  workspaceCount: number;
  hiddenWorkspaceCount: number;
  createdAt: string;
  updatedAt?: string | null;
}

export interface DashboardDetail extends DashboardSummary {
  /** Sent back with the builder's save; a save on an older version is refused (409). */
  version: string;
  createdByUserId?: string | null;
  updatedByUserId?: string | null;
  assignments: DashboardTargetView[];
  workspaces: DashboardWorkspaceView[];
  widgets: DashboardWidgetAdmin[];
  /**
   * WO-2026-12 F-6 (AM-1): the office workspace the dashboard is pinned to — its portfolio widgets work on it and
   * viewers get no choice. Left out when not pinned or when the caller cannot see it.
   */
  officeWorkspaceId?: string | null;
  officeWorkspaceTitle?: string | null;
  /** Pinned to a workspace the caller cannot see: it stays on save and is never named. */
  officeWorkspaceHidden: boolean;
  /** WO-2026-12 F-8: the context settings as stored (drill targets by id, whatever their state now). */
  context: DashboardContextSettings;
}

/** A target as the API takes it; `everyone` has no id. */
export interface DashboardTargetInput {
  targetType: DashboardTargetTypeName;
  targetId?: string;
}

/** One widget of the builder's body: `id` null = new. */
export interface DashboardDefinitionWidget {
  id?: string | null;
  widgetKey: string;
  title?: string | null;
  colSpan: number;
  settings: WidgetSettingValues;
  isVisible: boolean;
  workspaceIds: string[];
  audience: DashboardTargetInput[];
}

/** The whole dashboard as the builder holds it (`DashboardDraftDto`). */
export interface DashboardDraftBody {
  name: string;
  description?: string | null;
  sortOrder: number;
  isActive: boolean;
  workspaceIds: string[];
  assignments: DashboardTargetInput[];
  widgets: DashboardDefinitionWidget[];
  /**
   * WO-2026-12 F-6: pin to this office workspace (one the caller sees). Missing keeps what is stored;
   * `clearOfficeWorkspace` removes the pin (both together: 400). A change needs DashboardManagement.Edit.
   */
  officeWorkspaceId?: string;
  clearOfficeWorkspace?: boolean;
  /**
   * WO-2026-12 F-8: the context settings, all of them; missing = keep what is stored. The values that are stored are
   * no change (no Edit needed, accepted on a system dashboard); a changed drill target must be a live dashboard.
   */
  context?: DashboardContextSettings;
}

/** `PUT /api/admin/dashboards/{id}/definition` — all of it or nothing. */
export interface SaveDashboardDefinition extends DashboardDraftBody {
  version: string;
}

/** `POST /api/admin/dashboards/preview`. */
export interface DashboardPreviewRequest extends DashboardDraftBody {
  dashboardId?: string;
  /** A role or a user; missing = every switched-on widget. */
  as?: DashboardTargetInput;
}

export type DashboardPreviewHiddenReason = 'switchedOff' | 'notInCatalog' | 'audience' | 'permission' | 'notShown';

export interface DashboardPreviewWidget {
  index: number;
  widgetId?: string | null;
  widgetKey: WidgetKey | string;
  category?: WidgetCategoryName | null;
  title: string;
  customTitle?: string | null;
  takesYear: boolean;
  /** As on the dashboard page (WO-2026-15 DB-1); missing for a key that is not in the catalogue. */
  workspaceFilter?: WidgetWorkspaceFilter | null;
  colSpan: number;
  settings: WidgetSettingValues;
  /** Drawn for the person previewed (or, without one, switched on and in the catalogue). */
  shown: boolean;
  hiddenReason?: DashboardPreviewHiddenReason | null;
  requiredPermission?: string | null;
  /** The caller's own figures are included. */
  dataShown: boolean;
  data?: unknown;
  note?: string | null;
  failed: boolean;
}

export interface DashboardPreviewTab {
  dashboardId?: string | null;
  name: string;
  isSystem: boolean;
  systemKey?: string | null;
  isThis: boolean;
  assignedVia: DashboardTargetTypeName;
  widgetCount: number;
}

export interface DashboardPreview {
  year: number;
  as?: DashboardTargetView | null;
  getsThisDashboard?: boolean | null;
  notShownReason?: string | null;
  tabs: DashboardPreviewTab[];
  widgets: DashboardPreviewWidget[];
  /** The caller's own workspaces to narrow the preview to. */
  workspaces: DashboardWorkspaceOption[];
}

// ── The widget catalogue (GET /api/dashboards/widget-catalog) ───────────────

/**
 * One setting of a catalogue entry (`WidgetSettingDto`): the same shape as the client copy's fields — the API always
 * sends `type` ("integer", and since WO-2026-12 F-6 "boolean" / "choice" / "multiChoice", with `options`).
 */
export type WidgetCatalogSetting = WidgetSettingField;

export interface WidgetCatalogItem {
  key: WidgetKey;
  category: WidgetCategoryName;
  title: string;
  description: string;
  requiredPermission: string;
  defaultColSpan: number;
  settings: WidgetCatalogSetting[];
}

// ── User groups (/api/admin/user-groups) ────────────────────────────────────

export interface UserGroupSummary {
  id: string;
  name: string;
  description?: string | null;
  memberCount: number;
  activeMemberCount: number;
  /** Live dashboards whose assignments or widget audiences name the group. */
  dashboardCount: number;
  isDeleted: boolean;
  createdAt: string;
  updatedAt?: string | null;
}

export interface UserGroupMember {
  userId: string;
  fullName: string;
  email?: string | null;
  isActive: boolean;
  addedAt: string;
}

export interface UserGroupDetail extends UserGroupSummary {
  members: UserGroupMember[];
}
