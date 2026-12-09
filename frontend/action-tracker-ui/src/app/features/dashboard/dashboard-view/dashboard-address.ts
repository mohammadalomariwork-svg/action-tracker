// WO-2026-12 F-8: what a dashboard is shown for, as its address carries it, and where its breadcrumb steps and
// dashboard drills lead. Pure functions — DashboardViewComponent and DashboardNavigator call them, the spec covers each.

import { ParamMap } from '@angular/router';

import { DashboardContextSettings, DashboardDataContext, DashboardView } from '../../../models/dashboard-widget.model';
import { BreadcrumbItem } from '../../../shared/components/breadcrumb/breadcrumb.component';
import {
  Parsed, parseDepartment, parseId, parsePeriod, parseProjectType, parseRag, parseYear,
} from '../../../shared/utils/dashboard-context.util';
import { DashboardDrill, DashboardDrillTarget } from '../shared/drilldown.model';

/** The address's query keys. `root` is the client's own: the dashboard a drill started from (the breadcrumb's first step). */
export interface DashboardAddress {
  ws?: string;
  year?: string;
  dept?: string;
  project?: string;
  type?: string;
  rag?: string;
  period?: string;
  root?: string;
}

/** The order the keys are written in (an address written twice the same way compares equal). */
const KEYS: readonly (keyof DashboardAddress)[] = ['ws', 'year', 'dept', 'project', 'type', 'rag', 'period', 'root'];

/** Another name the address may give the workspace (WO-2026-15 DB-1); read, never written. */
const WORKSPACE_ALIAS = 'workspaceId';

/** The address names a workspace itself (as `ws` or `workspaceId`), valid or not — then no remembered choice applies. */
export function namesWorkspace(query: ParamMap): boolean {
  return query.has('ws') || query.has(WORKSPACE_ALIAS);
}

/** A dashboard uses the context when it shows a filter-bar control or requires a parameter (DashboardContextSettingsDto.UsesContext). */
export function usesContext(settings: DashboardContextSettings | null | undefined): boolean {
  if (!settings) return false;
  const bar = settings.filterBar;
  return bar.departments || bar.projectType || bar.rag || bar.period || settings.requires !== 'none';
}

/** What the page reads from an address: the values it uses, and why any other value was left out. */
export interface ReadAddress {
  values: DashboardAddress;
  /** One sentence per value left out because it is not one (the server's reason where it has one). */
  problems: string[];
}

/**
 * The address of `dashboard` as the page uses it: each value as the API takes it, or left out — with the reason
 * when it is not a value at all. Left out without a reason: a year on a dashboard that does not take one, the context
 * values on a dashboard that does not use them (a drill carries them to any target), and a `root` that is not
 * another of the viewer's dashboards.
 */
export function readAddress(
  query: ParamMap, dashboard: DashboardView, tabs: readonly DashboardView[], years: readonly number[],
): ReadAddress {
  const problems: string[] = [];
  const values: DashboardAddress = {};
  const take = (key: keyof DashboardAddress, parsed: Parsed) => {
    if (parsed.problem !== null) problems.push(parsed.problem);
    else if (parsed.value !== null) values[key] = parsed.value;
  };
  const raw = (key: string) => query.get(key);

  // WO-2026-15 DB-1: `workspaceId` (the API's name) is read as `ws` when there is none; the page then writes `ws`.
  take('ws', parseId(raw('ws') ?? raw(WORKSPACE_ALIAS), 'workspace'));
  if (dashboard.widgets.some(w => w.takesYear)) take('year', parseYear(raw('year'), years));
  if (usesContext(dashboard.context)) {
    take('dept', parseDepartment(raw('dept')));
    take('project', parseId(raw('project'), 'project'));
    take('type', parseProjectType(raw('type')));
    take('rag', parseRag(raw('rag')));
    take('period', parsePeriod(raw('period')));
  }
  const root = parseId(raw('root'), 'dashboard').value;
  if (root && root !== dashboard.id && tabs.some(t => t.id === root)) values.root = root;
  return { values, problems };
}

/** The query parameters of `values`, in a fixed order, the empty ones left out. */
export function addressParams(values: DashboardAddress): Record<string, string> {
  const params: Record<string, string> = {};
  for (const key of KEYS) {
    const value = values[key];
    if (value) params[key] = value;
  }
  return params;
}

/** The address as it stands (raw), in the same form, to tell whether the page must write it again. */
export function rawParams(query: ParamMap): Record<string, string> {
  const params: Record<string, string> = {};
  for (const key of query.keys) params[key] = query.get(key) ?? '';
  return params;
}

export function sameParams(a: Record<string, string>, b: Record<string, string>): boolean {
  const keys = Object.keys(a);
  return keys.length === Object.keys(b).length && keys.every(k => a[k] === b[k]);
}

/** A change the filter bar, a picker or a drill makes; `push` = a history entry (department, project, drill). */
export interface AddressChange {
  values: DashboardAddress;
  push: boolean;
}

/** Another workspace: the department and the project belong to the office, so they go. */
export function withWorkspace(values: DashboardAddress, ws: string | null): AddressChange {
  return { values: { ...values, ws: ws || undefined, dept: undefined, project: undefined }, push: false };
}

/** Another department (null = all): a project belongs to its department, so it goes. */
export function withDepartment(values: DashboardAddress, dept: string | null): AddressChange {
  return { values: { ...values, dept: dept || undefined, project: undefined }, push: true };
}

export function withProject(values: DashboardAddress, project: string | null): AddressChange {
  return { values: { ...values, project: project || undefined }, push: true };
}

/** Type, RAG, period or year: the same view filtered differently replaces the entry. */
export function withFilter(values: DashboardAddress, key: 'type' | 'rag' | 'period' | 'year', value: string | null): AddressChange {
  return { values: { ...values, [key]: value || undefined }, push: false };
}

// ── Drill targets ───────────────────────────────────────────────────────────

/** The dashboard a drill target names, when it is one of the viewer's dashboards with something on it for them. */
export function drillTarget(dashboard: DashboardView, tabs: readonly DashboardView[], target: DashboardDrillTarget): DashboardView | null {
  const id = dashboard.context?.drillTargets?.[target]?.toLowerCase();
  return id ? tabs.find(t => t.id === id) ?? null : null;
}

/** Where a dashboard drill leads: a dashboard with its address, a page of the app, or nowhere. */
export type DrillDestination =
  | { kind: 'dashboard'; dashboardId: string; change: AddressChange }
  | { kind: 'page'; commands: unknown[] }
  | { kind: 'none' };

/**
 * WO-2026-12 F-8, drill between dashboards: a department opens the department target with it, else filters this
 * dashboard; a project opens the project target with it, else the project page; tracker and roadmap open their target
 * and nothing without one. A target that is this dashboard filters it. A target carries the workspace, the period,
 * the department and the project — not the type or the RAG — and the dashboard the drill started from (`root`).
 */
export function drillDestination(
  drill: DashboardDrill, dashboard: DashboardView, tabs: readonly DashboardView[], values: DashboardAddress,
): DrillDestination {
  const target = drillTarget(dashboard, tabs, drill.target);
  const root = values.root ?? dashboard.id;
  const carried = (to: DashboardView, extra: DashboardAddress): DrillDestination => ({
    kind: 'dashboard',
    dashboardId: to.id,
    change: {
      values: { ws: values.ws, period: values.period, ...extra, root: to.id === root ? undefined : root },
      push: true,
    },
  });
  const here = (change: AddressChange): DrillDestination => ({ kind: 'dashboard', dashboardId: dashboard.id, change });

  switch (drill.target) {
    case 'department': {
      const dept = drill.departmentId?.toLowerCase();
      if (!dept) return { kind: 'none' };
      return target && target.id !== dashboard.id ? carried(target, { dept }) : here(withDepartment(values, dept));
    }
    case 'project': {
      const project = drill.projectId?.toLowerCase();
      if (!project) return { kind: 'none' };
      if (!target) return { kind: 'page', commands: ['/projects', project] };
      const dept = drill.departmentId?.toLowerCase() ?? values.dept;
      return target.id !== dashboard.id ? carried(target, { dept, project }) : here(withProject({ ...values, dept }, project));
    }
    case 'tracker':
    case 'roadmap':
      if (!target || target.id === dashboard.id) return { kind: 'none' };
      return carried(target, { dept: values.dept, project: values.project });
  }
}

// ── Breadcrumb ──────────────────────────────────────────────────────────────

/** A step's query parameters (the breadcrumb takes plain strings). */
function stepParams(values: DashboardAddress): Record<string, string> | undefined {
  const params = addressParams(values);
  return Object.keys(params).length ? params : undefined;
}

/**
 * Dashboard › the dashboard the drill started from › (this one, when it is not that dashboard's department or project
 * level) › department › project — each step a link but the last. Without a drill, department or project it is what
 * it always was: "Dashboard › name" (the Overview: "Dashboard").
 */
export function dashboardBreadcrumb(
  dashboard: DashboardView, tabs: readonly DashboardView[], values: DashboardAddress, context: DashboardDataContext | null,
): BreadcrumbItem[] {
  const top = (values.root && tabs.find(t => t.id === values.root)) || null;
  const department = values.dept && context?.departmentName && !context.departmentUnavailable ? context.departmentName : null;
  const project = values.project && context?.projectName && !context.projectUnavailable
    ? (context.projectCode ? `${context.projectCode} · ${context.projectName}` : context.projectName)
    : null;

  if (!top && !department && !project) {
    return dashboard.systemKey === 'overview'
      ? [{ label: 'Dashboard' }]
      : [{ label: 'Dashboard', route: '/dashboard' }, { label: dashboard.name }];
  }

  const base: DashboardAddress = { ws: values.ws, year: values.year, period: values.period };
  const first = top ?? dashboard;
  const items: BreadcrumbItem[] = [
    { label: 'Dashboard', route: '/dashboard' },
    { label: first.name, route: `/dashboard/${first.id}`, queryParams: stepParams(top ? base : { ...values, dept: undefined, project: undefined }) },
  ];

  const targets = top?.context?.drillTargets;
  const isLevel = !!top && [targets?.department, targets?.project].some(id => id?.toLowerCase() === dashboard.id);
  if (top && (!isLevel || (!department && !project))) {
    items.push({
      label: dashboard.name, route: `/dashboard/${dashboard.id}`,
      queryParams: stepParams({ ...values, dept: undefined, project: undefined }),
    });
  }

  if (department) {
    const isProjectLevel = !!top && targets?.project?.toLowerCase() === dashboard.id;
    const departmentLevel = isProjectLevel ? (drillTarget(top!, tabs, 'department') ?? top!) : dashboard;
    items.push({
      label: department, route: `/dashboard/${departmentLevel.id}`,
      queryParams: stepParams(departmentLevel.id === dashboard.id
        ? { ...values, project: undefined }
        : { ...base, dept: values.dept, root: departmentLevel.id === top?.id ? undefined : top?.id }),
    });
  }
  if (project) items.push({ label: project });

  // The page's own step is never a link.
  const last = items[items.length - 1];
  items[items.length - 1] = { label: last.label };
  return items;
}
