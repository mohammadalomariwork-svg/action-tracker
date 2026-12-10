import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { DashboardView } from '../../../models/dashboard-widget.model';
import { f8 } from '../../../shared/testing/f8-fixtures';
import { DashboardAddress } from './dashboard-address';
import { DashboardNavigator } from './dashboard-navigator';

describe('DashboardNavigator (WO-2026-12 F-8)', () => {
  let fx: ReturnType<typeof f8>;
  let nav: DashboardNavigator;
  let navigate: jasmine.Spy;
  const dashboard = signal<DashboardView | null>(null);
  const tabs = signal<readonly DashboardView[]>([]);
  const values = signal<DashboardAddress>({});

  const A1 = 'f8000000-0000-4000-8000-0000000000a1';
  const B1 = 'f8000000-0000-4000-8000-0000000000b1';
  const D1 = 'f8000000-0000-4000-8000-0000000000d1';
  const D2 = 'f8000000-0000-4000-8000-0000000000d2';
  const D3 = 'f8000000-0000-4000-8000-0000000000d3';
  const D4 = 'f8000000-0000-4000-8000-0000000000d4';
  const WS = 'f8000000-0000-4000-8000-000000000001';

  beforeEach(() => {
    fx = f8();
    TestBed.configureTestingModule({ providers: [provideRouter([]), DashboardNavigator] });
    navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
    nav = TestBed.inject(DashboardNavigator);
    dashboard.set(fx.viewPortfolio);
    tabs.set([fx.viewPlain, fx.viewPortfolio, fx.viewDepartment, fx.viewProject, fx.viewTracker]);
    values.set({ ws: WS, type: 'Strategic', rag: 'Red', period: 'thisYear' });
    nav.attach({ dashboard, tabs, values });
  });

  it('Open tracker / Open roadmap: only a target the viewer has, never the dashboard itself', () => {
    expect(nav.tracker()?.id).toBe(D4);
    expect(nav.roadmap()).toBeNull();
    expect(nav.canOpen('tracker')).toBeTrue();
    expect(nav.canOpen('roadmap')).toBeFalse();
    expect(nav.canOpen('department')).withContext('a department always leads somewhere').toBeTrue();

    tabs.set([fx.viewPortfolio]);
    expect(nav.tracker()).withContext('a target the viewer does not have').toBeNull();

    dashboard.set({ ...fx.viewTracker, context: { ...fx.viewTracker.context!, drillTargets: { tracker: D4.toUpperCase() } } });
    tabs.set([fx.viewTracker]);
    expect(nav.tracker()).withContext('itself').toBeNull();
  });

  it('a target id in another case still names the dashboard, and opens it', () => {
    dashboard.set({ ...fx.viewPortfolio, context: { ...fx.viewPortfolio.context!, drillTargets: { tracker: D4.toUpperCase(), roadmap: D3.toUpperCase() } } });
    expect(nav.tracker()?.id).toBe(D4);
    expect(nav.roadmap()?.id).toBe(D3);
    nav.open({ kind: 'dashboard', target: 'roadmap' });
    expect(navigate).toHaveBeenCalledOnceWith(['/dashboard', D3], { queryParams: { ws: WS, period: 'thisYear', root: D1 }, replaceUrl: false });
  });

  it('a department opens the department target with the workspace, the period and the start — not type or RAG', () => {
    nav.open({ kind: 'dashboard', target: 'department', departmentId: A1.toUpperCase() });
    expect(navigate).toHaveBeenCalledOnceWith(['/dashboard', D2], {
      queryParams: { ws: WS, dept: A1, period: 'thisYear', root: D1 }, replaceUrl: false,
    });
  });

  it('a project opens the project target with its department', () => {
    nav.open({ kind: 'dashboard', target: 'project', projectId: B1, departmentId: A1 });
    expect(navigate).toHaveBeenCalledOnceWith(['/dashboard', D3], {
      queryParams: { ws: WS, dept: A1, project: B1, period: 'thisYear', root: D1 }, replaceUrl: false,
    });
  });

  it('without targets: a department filters this dashboard, a project opens its page, tracker leads nowhere', () => {
    dashboard.set(fx.viewTracker);
    values.set({ ws: WS, period: 'thisYear' });
    nav.open({ kind: 'dashboard', target: 'department', departmentId: 'other' });
    expect(navigate).toHaveBeenCalledWith(['/dashboard', D4], {
      queryParams: { ws: WS, dept: 'other', period: 'thisYear' }, replaceUrl: false,
    });
    nav.open({ kind: 'dashboard', target: 'project', projectId: B1 });
    expect(navigate).toHaveBeenCalledWith(['/projects', B1]);
    navigate.calls.reset();
    nav.open({ kind: 'dashboard', target: 'tracker' });
    expect(navigate).not.toHaveBeenCalled();
  });

  it('go: a filter replaces the history entry, a department adds one', () => {
    nav.go(D1, { values: { ws: WS, rag: 'Amber' }, push: false });
    expect(navigate).toHaveBeenCalledWith(['/dashboard', D1], { queryParams: { ws: WS, rag: 'Amber' }, replaceUrl: true });
    nav.go(D1, { values: { dept: A1 }, push: true });
    expect(navigate).toHaveBeenCalledWith(['/dashboard', D1], { queryParams: { dept: A1 }, replaceUrl: false });
  });

  it('WO-2026-12 W-1: a type row sets, then clears, the type filter in place; only where the filter bar offers it', () => {
    expect(nav.typeFilterOffered()).toBeTrue();
    expect(nav.projectType()).toBe('Strategic');
    nav.setProjectType('Operational');
    const [commands, extras] = navigate.calls.mostRecent().args;
    expect(commands).toEqual(['/dashboard', D1]);
    expect(extras.queryParams).toEqual({ ws: WS, type: 'Operational', rag: 'Red', period: 'thisYear' });
    expect(extras.replaceUrl).withContext('the same view filtered differently').toBeTrue();
    nav.setProjectType(null);
    expect(navigate.calls.mostRecent().args[1].queryParams).toEqual({ ws: WS, rag: 'Red', period: 'thisYear' });

    navigate.calls.reset();
    dashboard.set(fx.viewPlain);
    expect(nav.typeFilterOffered()).toBeFalse();
    nav.setProjectType('Operational');
    expect(navigate).not.toHaveBeenCalled();
  });

  it('WO-2026-12 W-1: a department drill is offered with a department target or a dashboard that uses the context', () => {
    expect(nav.departmentDrillOffered()).toBeTrue();
    dashboard.set(fx.viewPlain);
    expect(nav.departmentDrillOffered()).toBeFalse();
  });

  it('WO-2026-12 W-4: listScope is the page\'s workspace and every context value, and follows the address', () => {
    expect(nav.listScope()).toEqual({
      workspaceId: WS,
      context: { departmentId: undefined, projectType: 'Strategic', rag: 'Red', period: 'thisYear' },
    });
    values.set({ ws: WS, dept: A1, period: '2026-10-01..2026-12-31' });
    expect(nav.listScope()).toEqual({
      workspaceId: WS,
      context: { departmentId: A1, projectType: undefined, rag: undefined, period: '2026-10-01..2026-12-31' },
    });
  });

  it('before a page is attached, nothing happens', () => {
    const fresh = TestBed.runInInjectionContext(() => new DashboardNavigator());
    fresh.open({ kind: 'dashboard', target: 'department', departmentId: A1 });
    expect(fresh.tracker()).toBeNull();
    expect(navigate).not.toHaveBeenCalled();
  });
});
