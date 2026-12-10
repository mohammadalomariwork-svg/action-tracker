// The Dashboards Management builder's draft (WO-2026-11 D-4): what the screen edits, compared with what was
// loaded, and turned into the one request that saves it (PUT /api/admin/dashboards/{id}/definition) or
// previews it (POST /api/admin/dashboards/preview). Pure functions — the spec covers each.

import {
  DashboardDefinitionWidget, DashboardDetail, DashboardDraftBody, DashboardPreviewRequest, DashboardTargetInput,
  DashboardTargetTypeName, DashboardTargetView, SaveDashboardDefinition, WidgetCatalogItem, WidgetCategoryName,
} from '../../../models/dashboard-admin.model';
import { DashboardContextSettings, WidgetSettingValues } from '../../../models/dashboard-widget.model';
import { DashboardRow, dashboardRows } from '../../dashboard/shared/dashboard-rows.util';

/** How the server's 409 for a stale version begins (DashboardVersion.Conflict). */
export const VERSION_CONFLICT = 'This dashboard was changed by someone else';

/** At most this many widgets on a dashboard (DashboardAdminService.MaxWidgets). */
export const MAX_WIDGETS = 50;
/** Name / title / description limits (DashboardNameRules). */
export const MAX_NAME = 100;
export const MAX_TITLE = 100;
export const MAX_DESCRIPTION = 1000;

/** A role, user, group or everyone, with what the screen shows for it. */
export interface DraftTarget {
  targetType: DashboardTargetTypeName;
  targetId: string;
  name: string;
  email?: string | null;
  /** False = matches nobody now; the server keeps it until it is removed. */
  isAvailable: boolean;
  note?: string | null;
}

export interface DraftWidget {
  /** Stable on the screen: the stored id, or `new-n` for a widget added in this session. */
  uid: string;
  /** The stored id; null = added in this session. */
  id: string | null;
  widgetKey: string;
  /** The administrator's title; '' = the catalogue's. */
  title: string;
  colSpan: number;
  settings: WidgetSettingValues;
  isVisible: boolean;
  /** The workspaces (the caller can see) the widget is narrowed to. */
  workspaceIds: string[];
  /** Links to workspaces the caller cannot see — kept by the server, never named. */
  hiddenWorkspaceCount: number;
  /** Empty = everyone who sees the dashboard. */
  audience: DraftTarget[];
  inCatalog: boolean;
}

/**
 * The dashboard's office workspace (WO-2026-12 F-6): `id` null = not pinned. `hidden` = pinned to a workspace this
 * administrator cannot see — kept by the server, never named, not changeable by them.
 */
export interface OfficePin {
  id: string | null;
  title: string | null;
  hidden: boolean;
}

export interface DashboardDraft {
  name: string;
  description: string;
  sortOrder: number;
  isActive: boolean;
  /** The workspaces (the caller can see) the dashboard is limited to; empty = each viewer's own. */
  workspaceIds: string[];
  hiddenWorkspaceCount: number;
  assignments: DraftTarget[];
  widgets: DraftWidget[];
  office: OfficePin;
  /** WO-2026-12 F-8: the context settings (filter bar, required parameter, drill targets, paper). */
  context: DashboardContextSettings;
}

/** The settings of a dashboard that has none (DashboardContextSettingsDto's defaults). */
export const DEFAULT_CONTEXT: DashboardContextSettings = {
  filterBar: { departments: false, projectType: false, rag: false, period: false },
  requires: 'none',
  drillTargets: {},
  paperSize: 'a4Landscape',
};

/** A copy of `settings` with every field present and the target ids in lower case (null = none). */
export function contextFrom(settings: DashboardContextSettings | null | undefined): DashboardContextSettings {
  const s = settings ?? DEFAULT_CONTEXT;
  const id = (value: string | null | undefined) => value ? value.toLowerCase() : null;
  return {
    filterBar: { ...DEFAULT_CONTEXT.filterBar, ...s.filterBar },
    requires: s.requires ?? 'none',
    drillTargets: {
      department: id(s.drillTargets?.department), project: id(s.drillTargets?.project),
      tracker: id(s.drillTargets?.tracker), roadmap: id(s.drillTargets?.roadmap),
    },
    paperSize: s.paperSize ?? 'a4Landscape',
  };
}

/** The draft with other context settings (a part of them). */
export function withContext(draft: DashboardDraft, change: Partial<Omit<DashboardContextSettings, 'filterBar' | 'drillTargets'>> & {
  filterBar?: Partial<DashboardContextSettings['filterBar']>;
  drillTargets?: Partial<DashboardContextSettings['drillTargets']>;
}): DashboardDraft {
  const c = draft.context;
  return {
    ...draft,
    context: contextFrom({
      ...c, ...change,
      filterBar: { ...c.filterBar, ...change.filterBar },
      drillTargets: { ...c.drillTargets, ...change.drillTargets },
    }),
  };
}

const target = (t: DashboardTargetView): DraftTarget => ({
  targetType: t.targetType, targetId: t.targetId, name: t.name, email: t.email ?? null,
  isAvailable: t.isAvailable, note: t.note ?? null,
});

/** The draft of a dashboard as the server returned it. */
export function draftFrom(d: DashboardDetail): DashboardDraft {
  return {
    name: d.name,
    description: d.description ?? '',
    sortOrder: d.sortOrder,
    isActive: d.isActive,
    workspaceIds: d.workspaces.map(w => w.workspaceId),
    hiddenWorkspaceCount: d.hiddenWorkspaceCount,
    assignments: d.assignments.map(target),
    office: { id: d.officeWorkspaceId ?? null, title: d.officeWorkspaceTitle ?? null, hidden: !!d.officeWorkspaceHidden },
    context: contextFrom(d.context),
    widgets: [...d.widgets].sort((a, b) => a.sortOrder - b.sortOrder).map(w => ({
      uid: w.id, id: w.id, widgetKey: w.widgetKey, title: w.title ?? '', colSpan: w.colSpan,
      settings: { ...(w.settings ?? {}) }, isVisible: w.isVisible,
      workspaceIds: w.workspaces.map(x => x.workspaceId), hiddenWorkspaceCount: w.hiddenWorkspaceCount,
      audience: w.audience.map(target), inCatalog: w.inCatalog,
    })),
  };
}

let nextUid = 0;

/** A widget added from the palette: the catalogue's width, no settings (their defaults), shown, for everyone. */
export function newWidget(entry: Pick<WidgetCatalogItem, 'key' | 'defaultColSpan'>): DraftWidget {
  return {
    uid: `new-${++nextUid}`, id: null, widgetKey: entry.key, title: '', colSpan: entry.defaultColSpan, settings: {},
    isVisible: true, workspaceIds: [], hiddenWorkspaceCount: 0, audience: [], inCatalog: true,
  };
}

// ── Rules the server applies (DashboardNameRules) — change both together ────

/** Trimmed, runs of white space as one space (`DashboardNameRules.Clean`). */
export function cleanText(raw: string | null | undefined): string {
  return (raw ?? '').trim().replace(/\s+/g, ' ');
}

// eslint-disable-next-line no-control-regex
const CONTROL = /[\u0000-\u001F\u007F-\u009F]/;

export function nameProblem(raw: string): string | null {
  const name = cleanText(raw);
  if (!name) return 'Enter a name for the dashboard.';
  if (CONTROL.test(name)) return 'The dashboard name contains a character that is not allowed.';
  if (name.length > MAX_NAME) return `The dashboard name can be at most ${MAX_NAME} characters.`;
  return null;
}

export function descriptionProblem(raw: string): string | null {
  return raw.trim().length > MAX_DESCRIPTION ? `The dashboard description can be at most ${MAX_DESCRIPTION} characters.` : null;
}

export function titleProblem(raw: string): string | null {
  const title = cleanText(raw);
  if (CONTROL.test(title)) return 'The widget title contains a character that is not allowed.';
  if (title.length > MAX_TITLE) return `The widget title can be at most ${MAX_TITLE} characters.`;
  return null;
}

/** The first thing in the draft the server would refuse that the screen can tell, or null. */
export function draftProblem(draft: DashboardDraft): string | null {
  const own = nameProblem(draft.name) ?? descriptionProblem(draft.description);
  if (own) return own;
  if (!Number.isInteger(draft.sortOrder)) return 'The sort order must be a whole number.';
  if (draft.widgets.length > MAX_WIDGETS) return `A dashboard can hold at most ${MAX_WIDGETS} widgets.`;
  for (let i = 0; i < draft.widgets.length; i++) {
    const problem = titleProblem(draft.widgets[i].title);
    if (problem) return `Widget ${i + 1}: ${problem}`;
  }
  return null;
}

// ── Requests ───────────────────────────────────────────────────────────────

/**
 * The pin as the API takes it: a hidden one is left out (kept); otherwise the chosen workspace, or
 * `clearOfficeWorkspace` for none. The server treats a value equal to what is stored as no change, so a save that
 * does not touch the pin needs no Edit and is accepted on a system dashboard.
 */
export function officeFields(office: OfficePin): Pick<DashboardDraftBody, 'officeWorkspaceId' | 'clearOfficeWorkspace'> {
  if (office.hidden) return {};
  return office.id ? { officeWorkspaceId: office.id } : { clearOfficeWorkspace: true };
}

/** The draft with another office workspace (null = none). */
export function withOfficeWorkspace(draft: DashboardDraft, id: string | null, title: string | null): DashboardDraft {
  return { ...draft, office: { id, title: id ? title : null, hidden: false } };
}

const targetInput = (t: DraftTarget): DashboardTargetInput =>
  t.targetType === 'everyone' ? { targetType: 'everyone' } : { targetType: t.targetType, targetId: t.targetId };

function body(draft: DashboardDraft): DashboardDraftBody {
  return {
    name: cleanText(draft.name),
    description: draft.description.trim() || null,
    sortOrder: draft.sortOrder,
    isActive: draft.isActive,
    workspaceIds: [...draft.workspaceIds],
    assignments: draft.assignments.map(targetInput),
    widgets: draft.widgets.map((w): DashboardDefinitionWidget => ({
      id: w.id, widgetKey: w.widgetKey, title: cleanText(w.title) || null, colSpan: w.colSpan, settings: { ...w.settings },
      isVisible: w.isVisible, workspaceIds: [...w.workspaceIds], audience: w.audience.map(targetInput),
    })),
    ...officeFields(draft.office),
    // Always sent: the stored values are no change on the server (no Edit needed, accepted on a system dashboard).
    context: contextFrom(draft.context),
  };
}

/** The builder's save: the whole draft and the version it was built on. */
export function saveBody(draft: DashboardDraft, version: string): SaveDashboardDefinition {
  return { ...body(draft), version };
}

/** The preview of the draft; `as` = a role or a user whose layout to show (figures stay the caller's). */
export function previewBody(draft: DashboardDraft, dashboardId: string, as?: DashboardTargetInput): DashboardPreviewRequest {
  return { ...body(draft), dashboardId, ...(as ? { as } : {}) };
}

// ── Changes ────────────────────────────────────────────────────────────────

const targetKeys = (list: readonly DraftTarget[]) => list.map(t => `${t.targetType}:${t.targetId.toLowerCase()}`).sort();
const sorted = (ids: readonly string[]) => [...ids].map(id => id.toLowerCase()).sort();
const settingsKey = (s: WidgetSettingValues) => JSON.stringify(Object.keys(s).sort().map(k => [k, s[k]]));

/** What the server compares: details, active flag, links, assignments and each widget, in order. */
function parts(draft: DashboardDraft) {
  return {
    details: JSON.stringify([cleanText(draft.name), draft.description.trim(), draft.sortOrder]),
    active: draft.isActive,
    links: JSON.stringify(sorted(draft.workspaceIds)),
    office: JSON.stringify([draft.office.hidden, (draft.office.id ?? '').toLowerCase()]),
    context: JSON.stringify(contextFrom(draft.context)),
    assignments: JSON.stringify(targetKeys(draft.assignments)),
    layout: JSON.stringify(draft.widgets.map(w => [
      w.id ?? w.uid, w.widgetKey, cleanText(w.title), w.colSpan, settingsKey(w.settings), w.isVisible, sorted(w.workspaceIds),
    ])),
    audience: JSON.stringify(draft.widgets.map(w => [w.id ?? w.uid, targetKeys(w.audience)])),
  };
}

/**
 * Which permissions the changes from `original` to `draft` need — the server's split: details, the active flag,
 * links, the office workspace (F-6), the context settings (F-8) and the layout need Edit; assignments and widget
 * audiences need Assign. A removed widget takes its audience with it (Edit only); a new widget with an audience needs
 * Assign too.
 */
export function changedParts(original: DashboardDraft, draft: DashboardDraft): { edit: boolean; assign: boolean } {
  const a = parts(original);
  const b = parts(draft);
  const before = new Map(original.widgets.map(w => [w.uid, JSON.stringify(targetKeys(w.audience))]));
  const audience = draft.widgets.some(w => {
    const was = before.get(w.uid);
    const now = JSON.stringify(targetKeys(w.audience));
    return was === undefined ? w.audience.length > 0 : was !== now;
  });
  return {
    edit: a.details !== b.details || a.active !== b.active || a.links !== b.links || a.office !== b.office
      || a.context !== b.context || a.layout !== b.layout,
    assign: a.assignments !== b.assignments || audience,
  };
}

export function isDirty(original: DashboardDraft, draft: DashboardDraft): boolean {
  const changed = changedParts(original, draft);
  return changed.edit || changed.assign;
}

// ── Layout ─────────────────────────────────────────────────────────────────

/** A widget is drawn when it is switched on and still in the catalogue. */
export function isDrawn(w: DraftWidget): boolean {
  return w.isVisible && w.inCatalog;
}

/**
 * The rows a viewer who sees every drawn widget gets — the renderer's own `dashboardRows`. A viewer who does not
 * see one (its audience, a permission) gets the rows of the rest: "Preview as" shows those.
 */
export function layoutRows(draft: DashboardDraft): DashboardRow<DraftWidget>[] {
  return dashboardRows(draft.widgets.filter(isDrawn));
}

/** The share of the row each block of a row takes, as the renderer's grid classes draw it. */
export function rowWidths(layout: DashboardRow<unknown>['layout']): number[] {
  switch (layout) {
    case 'full':    return [1];
    case 'halves':  return [1 / 2, 1 / 2];
    case 'thirds':  return [1 / 3, 1 / 3, 1 / 3];
    case 'one-two': return [1 / 3, 2 / 3];
    case 'two-one': return [2 / 3, 1 / 3];
  }
}

/** `list` with the item at `from` moved to `to`. */
export function moved<T>(list: readonly T[], from: number, to: number): T[] {
  const copy = [...list];
  if (from < 0 || from >= copy.length) return copy;
  const [item] = copy.splice(from, 1);
  copy.splice(Math.max(0, Math.min(to, copy.length)), 0, item);
  return copy;
}

/**
 * New dashboard links: widget narrowings the caller can see that fall outside them are dropped (a widget can only
 * narrow its dashboard; the server refuses a new one outside). Returns the widgets whose narrowing changed.
 */
export function withDashboardLinks(draft: DashboardDraft, links: string[]): { draft: DashboardDraft; narrowed: DraftWidget[] } {
  if (links.length === 0) return { draft: { ...draft, workspaceIds: [] }, narrowed: [] };
  const allowed = new Set(links.map(id => id.toLowerCase()));
  const narrowed: DraftWidget[] = [];
  const widgets = draft.widgets.map(w => {
    const kept = w.workspaceIds.filter(id => allowed.has(id.toLowerCase()));
    if (kept.length === w.workspaceIds.length) return w;
    const changed = { ...w, workspaceIds: kept };
    narrowed.push(changed);
    return changed;
  });
  return { draft: { ...draft, workspaceIds: links, widgets }, narrowed };
}

// ── Words ──────────────────────────────────────────────────────────────────

export const CATEGORY_LABEL: Record<WidgetCategoryName, string> = {
  strategy: 'Strategy', projects: 'Projects', tasks: 'Tasks', staffPerformance: 'Staff performance', risks: 'Risks',
  portfolio: 'Portfolio', officeActions: 'Office actions',   // WO-2026-12 W-1
  project: 'Project',   // WO-2026-12 W-3
  roadmap: 'Roadmap',   // WO-2026-12 W-5
};

export const CATEGORY_ORDER: readonly WidgetCategoryName[] =
  ['strategy', 'projects', 'tasks', 'staffPerformance', 'risks', 'portfolio', 'officeActions',
   'project',   // WO-2026-12 W-3
   'roadmap'];   // WO-2026-12 W-5

/** "Everyone", "2 roles · 1 user", "Nobody yet" — who a dashboard is assigned to. */
export function assignedSummary(s: { isForEveryone: boolean; roleCount: number; userCount: number; groupCount: number }): string {
  if (s.isForEveryone) return 'Everyone';
  const bits = [
    s.roleCount ? `${s.roleCount} role${s.roleCount === 1 ? '' : 's'}` : '',
    s.userCount ? `${s.userCount} user${s.userCount === 1 ? '' : 's'}` : '',
    s.groupCount ? `${s.groupCount} group${s.groupCount === 1 ? '' : 's'}` : '',
  ].filter(Boolean);
  return bits.length ? bits.join(' · ') : 'Nobody yet';
}

/** The span as words, for the span control and screen readers. */
export function spanLabel(colSpan: number): string {
  return colSpan >= 3 ? 'Full width' : colSpan === 2 ? 'Two thirds' : 'One third';
}

export const HIDDEN_REASON_LABEL: Record<string, string> = {
  switchedOff: 'Switched off',
  notInCatalog: 'No longer in the catalogue',
  audience: 'Not in its audience',
  permission: 'Lacks its permission',
  notShown: 'Not shown to them',
};
