import { convertToParamMap } from '@angular/router';

import { DashboardView } from '../../../models/dashboard-widget.model';
import { f8 } from '../../../shared/testing/f8-fixtures';
import {
  addressParams, dashboardBreadcrumb, drillDestination, drillTarget, namesWorkspace, readAddress, sameParams, usesContext, withDepartment,
  withFilter, withProject, withWorkspace,
} from './dashboard-address';

const YEARS = [2024, 2025, 2026, 2027];
const WS = 'f8000000-0000-4000-8000-000000000001';
const A1 = 'f8000000-0000-4000-8000-0000000000a1';
const PROJ = 'f8000000-0000-4000-8000-0000000000b1';

describe('dashboard-address (WO-2026-12 F-8)', () => {
  let fx: ReturnType<typeof f8>;
  let portfolio: DashboardView, department: DashboardView, project: DashboardView, tracker: DashboardView, plain: DashboardView;
  let tabs: DashboardView[];
  beforeEach(() => {
    fx = f8();
    ({ viewPortfolio: portfolio, viewDepartment: department, viewProject: project, viewTracker: tracker, viewPlain: plain } = fx);
    tabs = [plain, portfolio, department, project, tracker];
  });
  const read = (query: Record<string, string>, dashboard = portfolio) => readAddress(convertToParamMap(query), dashboard, tabs, YEARS);

  describe('usesContext', () => {
    it('a filter-bar control or a required parameter', () => {
      expect(usesContext(portfolio.context)).toBeTrue();
      expect(usesContext(project.context)).toBeTrue();
      expect(usesContext(plain.context)).toBeFalse();
      expect(usesContext({ ...portfolio.context!, filterBar: { departments: false, projectType: false, rag: false, period: false }, requires: 'none' }))
        .withContext('drill targets and paper alone do not').toBeFalse();
      expect(usesContext({ ...portfolio.context!, filterBar: { departments: false, projectType: false, rag: false, period: false }, requires: 'department' }))
        .toBeTrue();
    });
  });

  describe('readAddress', () => {
    it('takes each value as the API takes it', () => {
      const { values, problems } = read({ ws: WS.toUpperCase(), dept: A1.toUpperCase(), project: PROJ, type: 'strategic', rag: 'AMBER', period: 'THISYEAR' });
      expect(problems).toEqual([]);
      expect(values).toEqual({ ws: WS, dept: A1, project: PROJ, type: 'Strategic', rag: 'Amber', period: 'thisYear' });
    });

    it('leaves out what is not a value, saying why — the server\'s reasons', () => {
      const { values, problems } = read({ ws: 'B', dept: 'finance', project: 'x', type: 'both', rag: 'Blue', period: 'lastYear' });
      expect(values).toEqual({});
      expect(problems).toEqual([
        '"B" is not a workspace.',
        '"finance" is not a department. Use a department\'s id or "other".',
        '"x" is not a project.',
        '"both" is not a project type. Use Operational or Strategic.',
        '"Blue" is not a RAG. Use Red, Amber, Green.',
        '"lastYear" is not a period. Use thisMonth, thisQuarter, thisYear or a range of days yyyy-MM-dd..yyyy-MM-dd.',
      ]);
    });

    it('a dashboard without the context ignores its values silently, and keeps the workspace', () => {
      const { values, problems } = read({ ws: WS, dept: A1, type: 'Strategic', rag: 'bad', period: 'bad' }, plain);
      expect(values).toEqual({ ws: WS });
      expect(problems).toEqual([]);
    });

    it('WO-2026-15 DB-1: ?workspaceId= is read as ws, which wins over it; it is never written back', () => {
      expect(read({ workspaceId: WS.toUpperCase() }, plain).values).toEqual({ ws: WS });
      expect(read({ ws: A1, workspaceId: WS }, plain).values).toEqual({ ws: A1 });
      expect(addressParams(read({ workspaceId: WS }, plain).values)).toEqual({ ws: WS });
      const bad = read({ workspaceId: 'not-an-id' }, plain);
      expect(bad.values).toEqual({});
      expect(bad.problems.length).withContext('a value that is not one is said, as for ws').toBe(1);
      expect(bad.problems).toEqual(read({ ws: 'not-an-id' }, plain).problems);
    });

    it('WO-2026-15 DB-1: namesWorkspace — the address names one itself, valid or not', () => {
      expect(namesWorkspace(convertToParamMap({ ws: WS }))).toBeTrue();
      expect(namesWorkspace(convertToParamMap({ workspaceId: 'x' }))).toBeTrue();
      expect(namesWorkspace(convertToParamMap({ ws: '' }))).toBeTrue();
      expect(namesWorkspace(convertToParamMap({ dept: A1, year: '2025' }))).toBeFalse();
    });

    it('the year only where a widget measures one, and only one it offers', () => {
      expect(read({ year: '2025' }).values).withContext('no widget takes a year').toEqual({});
      const strategy = { ...plain, widgets: [{ ...plain.widgets[0], takesYear: true }] };
      expect(read({ year: '2025' }, strategy).values).toEqual({ year: '2025' });
      expect(read({ year: '1990' }, strategy).problems).toEqual(['"1990" is not a year this dashboard offers.']);
    });

    it('root: another of the viewer\'s dashboards only — itself, an unknown one or a non-id is dropped silently', () => {
      expect(read({ root: portfolio.id.toUpperCase() }, department).values).toEqual({ root: portfolio.id });
      expect(read({ root: department.id }, department).values).withContext('itself').toEqual({});
      expect(read({ root: 'f8000000-0000-4000-8000-0000000000ff' }, department).values).withContext('not one of theirs').toEqual({});
      expect(read({ root: 'nope' }, department)).toEqual({ values: {}, problems: [] });
    });
  });

  describe('writing', () => {
    it('in a fixed order, the empty values left out', () => {
      expect(Object.keys(addressParams({ root: 'r', period: 'thisYear', rag: 'Red', type: 'Strategic', project: 'p', dept: 'd', year: '2025', ws: 'w' })))
        .toEqual(['ws', 'year', 'dept', 'project', 'type', 'rag', 'period', 'root']);
      expect(addressParams({ ws: undefined, dept: '' })).toEqual({});
      expect(sameParams({ a: '1' }, { a: '1' })).toBeTrue();
      expect(sameParams({ a: '1' }, { a: '1', b: '2' })).toBeFalse();
      expect(sameParams({ a: '1', b: '2' }, { b: '2', a: '1' })).withContext('order does not matter').toBeTrue();
      expect(sameParams({ a: '1' }, { a: '2' })).withContext('a value that differs').toBeFalse();
      expect(sameParams({ ws: WS }, { ws: WS.toUpperCase() })).withContext('written as asked: the canonical form is compared').toBeFalse();
    });

    it('department and project add a history entry; workspace, type, RAG, period and year replace it', () => {
      const v = { ws: WS, dept: A1, project: PROJ, type: 'Strategic', rag: 'Red', period: 'thisYear', root: portfolio.id };
      expect(withDepartment(v, 'other')).toEqual({ values: { ...v, dept: 'other', project: undefined }, push: true });
      expect(withDepartment(v, null).values.dept).toBeUndefined();
      expect(withProject(v, null)).toEqual({ values: { ...v, project: undefined }, push: true });
      expect(withWorkspace(v, 'w2')).withContext('the department and the project belong to the office')
        .toEqual({ values: { ...v, ws: 'w2', dept: undefined, project: undefined }, push: false });
      expect(withFilter(v, 'rag', 'Green')).toEqual({ values: { ...v, rag: 'Green' }, push: false });
      expect(withFilter(v, 'period', null).values.period).toBeUndefined();
    });
  });

  describe('drill targets', () => {
    it('only a dashboard the viewer has', () => {
      expect(drillTarget(portfolio, tabs, 'department')?.id).toBe(department.id);
      expect(drillTarget(portfolio, tabs, 'roadmap')).toBeNull();
      expect(drillTarget(portfolio, [plain, portfolio], 'department')).withContext('not one of theirs').toBeNull();
    });

    it('a target id is matched without regard to case', () => {
      const upper = { ...portfolio, context: { ...portfolio.context!, drillTargets: { department: department.id.toUpperCase(), tracker: tracker.id.toUpperCase() } } };
      expect(drillTarget(upper, tabs, 'department')?.id).toBe(department.id);
      expect(drillDestination({ kind: 'dashboard', target: 'tracker' }, upper, tabs, {}))
        .toEqual({ kind: 'dashboard', dashboardId: tracker.id, change: { values: { ws: undefined, period: undefined, dept: undefined, project: undefined, root: portfolio.id }, push: true } });
    });

    const values = { ws: WS, period: '2026-01-01..2026-03-31', type: 'Strategic', rag: 'Red', year: '2025' };

    it('a department opens its target with the workspace and period (not type, RAG or year), from this dashboard', () => {
      expect(drillDestination({ kind: 'dashboard', target: 'department', departmentId: A1.toUpperCase() }, portfolio, tabs, values)).toEqual({
        kind: 'dashboard', dashboardId: department.id,
        change: { values: { ws: WS, period: values.period, dept: A1, root: portfolio.id }, push: true },
      });
    });

    it('without a target it filters this dashboard (keeping its filters), and so does a target the viewer lacks', () => {
      const here = { kind: 'dashboard', dashboardId: tracker.id, change: { values: { ...values, dept: 'other', project: undefined }, push: true } };
      expect(drillDestination({ kind: 'dashboard', target: 'department', departmentId: 'other' }, tracker, tabs, values)).toEqual(here as never);
      expect(drillDestination({ kind: 'dashboard', target: 'department', departmentId: A1 }, portfolio, [plain, portfolio], values))
        .toEqual({ kind: 'dashboard', dashboardId: portfolio.id, change: { values: { ...values, dept: A1, project: undefined }, push: true } });
    });

    it('a project opens its target with the department, else the project page', () => {
      const v = { ...values, dept: A1, root: portfolio.id };
      expect(drillDestination({ kind: 'dashboard', target: 'project', projectId: PROJ }, department, tabs, v)).toEqual({
        kind: 'dashboard', dashboardId: project.id,
        change: { values: { ws: WS, period: values.period, dept: A1, project: PROJ, root: portfolio.id }, push: true },
      });
      expect(drillDestination({ kind: 'dashboard', target: 'project', projectId: PROJ.toUpperCase() }, tracker, tabs, values))
        .toEqual({ kind: 'page', commands: ['/projects', PROJ] });
    });

    it('a department target that is this dashboard filters it (keeping its filters, no root)', () => {
      const self = { ...department, context: { ...department.context!, drillTargets: { department: department.id } } };
      expect(drillDestination({ kind: 'dashboard', target: 'department', departmentId: A1 }, self, [self], values))
        .toEqual({ kind: 'dashboard', dashboardId: department.id, change: { values: { ...values, dept: A1, project: undefined }, push: true } });
    });

    it('a tracker or roadmap target that is this dashboard leads nowhere', () => {
      const self = { ...tracker, context: { ...tracker.context!, drillTargets: { tracker: tracker.id, roadmap: tracker.id } } };
      expect(drillDestination({ kind: 'dashboard', target: 'tracker' }, self, [self], values)).toEqual({ kind: 'none' });
      expect(drillDestination({ kind: 'dashboard', target: 'roadmap' }, self, [self], values)).toEqual({ kind: 'none' });
    });

    it('a project target that is this dashboard filters it', () => {
      const self = { ...project, context: { ...project.context!, drillTargets: { project: project.id } } };
      expect(drillDestination({ kind: 'dashboard', target: 'project', projectId: PROJ }, self, [self], { ws: WS }))
        .toEqual({ kind: 'dashboard', dashboardId: project.id, change: { values: { ws: WS, dept: undefined, project: PROJ }, push: true } });
    });

    it('tracker and roadmap open their target with the department and project; nothing without one', () => {
      const v = { ws: WS, dept: A1, project: PROJ, rag: 'Red', root: portfolio.id };
      expect(drillDestination({ kind: 'dashboard', target: 'tracker' }, project, tabs, v)).toEqual({
        kind: 'dashboard', dashboardId: tracker.id,
        change: { values: { ws: WS, period: undefined, dept: A1, project: PROJ, root: portfolio.id }, push: true },
      });
      expect(drillDestination({ kind: 'dashboard', target: 'roadmap' }, project, tabs, v)).toEqual({ kind: 'none' });
    });

    it('a drill that returns to where it started carries no root', () => {
      const back = { ...tracker, context: { ...tracker.context!, drillTargets: { tracker: portfolio.id } } };
      const d = drillDestination({ kind: 'dashboard', target: 'tracker' }, back, [back, portfolio], { root: portfolio.id });
      expect(d.kind === 'dashboard' && d.change.values.root).toBeUndefined();
    });

    it('a department or project drill without its id goes nowhere', () => {
      expect(drillDestination({ kind: 'dashboard', target: 'department' }, portfolio, tabs, {})).toEqual({ kind: 'none' });
      expect(drillDestination({ kind: 'dashboard', target: 'project' }, portfolio, tabs, {})).toEqual({ kind: 'none' });
    });
  });

  describe('the breadcrumb', () => {
    const labels = (items: { label: string }[]) => items.map(i => i.label);

    it('without a drill, department or project it is what it was', () => {
      const overview = { ...plain, systemKey: 'overview' as const, name: 'Overview' };
      expect(dashboardBreadcrumb(overview, tabs, {}, null)).toEqual([{ label: 'Dashboard' }]);
      expect(dashboardBreadcrumb(plain, tabs, { ws: WS }, null)).toEqual([{ label: 'Dashboard', route: '/dashboard' }, { label: 'Action Items' }]);
      expect(dashboardBreadcrumb(portfolio, tabs, { ws: WS }, fx.contextReady)).toEqual([{ label: 'Dashboard', route: '/dashboard' }, { label: 'Office portfolio' }]);
    });

    it('dashboard › department: the dashboard step drops the department and keeps the filters', () => {
      const items = dashboardBreadcrumb(portfolio, tabs, { ws: WS, dept: A1, rag: 'Red' }, fx.contextDepartment);
      expect(labels(items)).toEqual(['Dashboard', 'Office portfolio', 'Academic <Affairs>']);
      expect(items[1]).toEqual({ label: 'Office portfolio', route: `/dashboard/${portfolio.id}`, queryParams: { ws: WS, rag: 'Red' } });
      expect(items[2]).withContext('the page\'s own step is no link').toEqual({ label: 'Academic <Affairs>' });
    });

    it('a department the server answered as not available is not a step (hidden = unknown)', () => {
      expect(labels(dashboardBreadcrumb(portfolio, tabs, { dept: A1 }, fx.contextDepartmentUnavailable)))
        .toEqual(['Dashboard', 'Office portfolio']);
    });

    it('drilled: the dashboard it started from › department (the department level is not a step of its own)', () => {
      const items = dashboardBreadcrumb(department, tabs, { ws: WS, period: 'thisYear', dept: A1, root: portfolio.id }, fx.contextDepartment);
      expect(labels(items)).toEqual(['Dashboard', 'Office portfolio', 'Academic <Affairs>']);
      expect(items[1].queryParams).withContext('the start, as it was').toEqual({ ws: WS, period: 'thisYear' });
    });

    it('drilled to a project: start › department (linked to the department level) › project', () => {
      const items = dashboardBreadcrumb(project, tabs, { ws: WS, dept: A1, project: PROJ, root: portfolio.id }, fx.contextProject);
      expect(labels(items)).toEqual(['Dashboard', 'Office portfolio', 'Academic <Affairs>', 'PRJ-2026-071 · Student <portal> renewal']);
      expect(items[2]).toEqual({
        label: 'Academic <Affairs>', route: `/dashboard/${department.id}`, queryParams: { ws: WS, dept: A1, root: portfolio.id },
      });
    });

    it('a project directly on a dashboard: dashboard › department (this dashboard without the project) › project', () => {
      const items = dashboardBreadcrumb(project, tabs, { dept: A1, project: PROJ }, fx.contextProject);
      expect(labels(items)).toEqual(['Dashboard', 'Project view', 'Academic <Affairs>', 'PRJ-2026-071 · Student <portal> renewal']);
      expect(items[2]).toEqual({ label: 'Academic <Affairs>', route: `/dashboard/${project.id}`, queryParams: { dept: A1 } });
    });

    it('a level opened without its parameter yet names itself after the start', () => {
      expect(labels(dashboardBreadcrumb(department, tabs, { root: portfolio.id }, fx.contextMissingDepartment)))
        .toEqual(['Dashboard', 'Office portfolio', 'Department view']);
    });

    it('another dashboard opened from the start (tracker) is its own step', () => {
      const items = dashboardBreadcrumb(tracker, tabs, { ws: WS, dept: A1, root: portfolio.id }, fx.contextDepartment);
      expect(labels(items)).toEqual(['Dashboard', 'Office portfolio', 'Office action tracker', 'Academic <Affairs>']);
      expect(items[2]).toEqual({ label: 'Office action tracker', route: `/dashboard/${tracker.id}`, queryParams: { ws: WS, root: portfolio.id } });
    });
  });
});
