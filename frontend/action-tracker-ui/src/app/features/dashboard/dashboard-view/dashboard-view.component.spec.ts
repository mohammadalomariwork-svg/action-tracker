import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of } from 'rxjs';

import { errorInterceptor } from '../../../core/interceptors/error.interceptor';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import {
  DashboardData, DashboardView, DashboardViewWidget, DashboardWorkspaceOption, WidgetKey, WidgetWorkspaceFilter,
} from '../../../models/dashboard-widget.model';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { WIDGET_DATA } from '../widgets/testing/widget-test-data';
import { DashboardViewComponent } from './dashboard-view.component';
import { DASHBOARD_WORKSPACE_MEMORY_KEY } from './dashboard-workspace-memory';
import { Db1Fixtures, db1 } from '../../../shared/testing/db1-fixtures';
import { Db2Fixtures, db2 } from '../../../shared/testing/db2-fixtures';
import { dashboardMatcher } from './dashboard.matcher';

@Component({ standalone: true, template: 'elsewhere' })
class ElsewhereComponent {}

const id = (n: number) => `d3000000-0000-4000-8000-00000000000${n}`;
/**
 * How a catalogue widget follows a chosen workspace (WidgetCatalog.cs, WO-2026-15 DB-1). Since DB-2 every widget drawn
 * here follows it (the strategy widgets too); only the portfolio widgets take it as the office.
 */
const RELATION: Partial<Record<WidgetKey, WidgetWorkspaceFilter>> = {};
const widget = (key: WidgetKey, colSpan = 3, over: Partial<DashboardViewWidget> = {}): DashboardViewWidget => ({
  id: `w-${key}`, widgetKey: key, title: key, takesYear: key.startsWith('strategy.'), colSpan, sortOrder: 1, settings: {},
  workspaceFilter: RELATION[key] ?? 'follows', ...over });
const board = (n: number, name: string, widgets: DashboardViewWidget[], over: Partial<DashboardView> = {}): DashboardView => ({
  id: id(n), name, description: `About ${name}`, isSystem: false, sortOrder: n, assignedVia: 'everyone', widgets, ...over });

const OVERVIEW = board(1, 'Overview', [widget('actions.summary'), widget('actions.my-actions', 2), widget('staff.team-activity', 2), widget('actions.recent')],
  { isSystem: true, systemKey: 'overview' });
const ACTIONS = board(2, 'Action Items', [widget('actions.stats'), widget('actions.status', 2), widget('actions.by-workspace', 2)], { isSystem: true, systemKey: 'actions' });
const STRATEGY = board(4, 'Strategy', [widget('strategy.stats'), widget('strategy.plans')], { isSystem: true, systemKey: 'strategy' });
const CUSTOM = board(7, 'Deans', [widget('actions.by-priority', 1), widget('actions.by-tag', 2)]);
const NOTHING = board(8, 'Hidden', []);

const dataOf = (b: DashboardView, over: Partial<DashboardData> = {}): DashboardData => ({
  dashboardId: b.id, year: 2026, workspaces: [],
  widgets: b.widgets.map(w => ({ widgetId: w.id, widgetKey: w.widgetKey, settings: {}, data: WIDGET_DATA[w.widgetKey], failed: false })), ...over });

describe('DashboardViewComponent (WO-2026-11 D-3)', () => {
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  let canCreate: boolean;
  let toasts: string[];

  beforeEach(() => {
    canCreate = true;
    toasts = [];
    sessionStorage.removeItem(DASHBOARD_WORKSPACE_MEMORY_KEY);
    TestBed.configureTestingModule({ providers: [
      provideRouter([{ matcher: dashboardMatcher, component: DashboardViewComponent }, { path: '**', component: ElsewhereComponent }]),
      provideHttpClient(withInterceptors([errorInterceptor])), provideHttpClientTesting(),
      { provide: AuthService, useValue: { currentUser$: of({ userId: 'u1', displayName: 'Sara Khalil', roles: [] }) } },
      { provide: ToastService, useValue: { error: (m: string) => toasts.push(m), success: () => {}, info: () => {} } },
      { provide: PermissionStateService, useValue: { permissions$: of([]), hasPermission: () => canCreate } },
    ] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  const el = () => harness.routeNativeElement as HTMLElement;
  const text = (sel: string) => [...el().querySelectorAll(sel)].map(e => e.textContent!.replace(/\s+/g, ' ').trim());
  const render = async () => { harness.detectChanges(); await harness.fixture.whenStable(); harness.detectChanges(); };
  const one = (url: string | RegExp): TestRequest => http.expectOne(r => typeof url === 'string' ? r.urlWithParams.endsWith(url) : url.test(r.urlWithParams));
  const state = () => text('.dash-state p')[0];

  async function open(url: string, mine: DashboardView[] | 'fail'): Promise<void> {
    harness = await RouterTestingHarness.create(url);
    const request = one('/dashboards/mine');
    if (mine === 'fail') request.flush({ success: false, message: 'No connection.' }, { status: 503, statusText: 'x' });
    else request.flush({ success: true, data: mine });
    await render();
  }
  async function answer(b: DashboardView, over: Partial<DashboardData> = {}, query = ''): Promise<TestRequest> {
    const request = one(`/dashboards/${b.id}/data${query}`);
    request.flush({ success: true, data: dataOf(b, over) });
    await render();
    return request;
  }
  async function choose(label: string, value: string): Promise<void> {
    const select = el().querySelector<HTMLSelectElement>(`select[aria-label^="${label}"]`)!;
    select.value = [...select.options].find(o => o.textContent!.trim() === value)!.value;
    select.dispatchEvent(new Event('change'));
    await render();
  }
  const tabs = () => [...el().querySelectorAll('app-dash-tabs a')].map(a => a.textContent!.trim() + (a.getAttribute('aria-current') === 'page' ? '*' : ''));

  it('/dashboard shows the first dashboard with one request for all its widgets, and stays at that address', async () => {
    await open('/dashboard', [OVERVIEW, ACTIONS, CUSTOM]);
    expect(el().querySelectorAll('.ds__skel, .chart-skel, .sk-row').length).withContext('each widget shows it is loading').toBeGreaterThan(3);
    await answer(OVERVIEW);
    expect(TestBed.inject(Router).url).toBe('/dashboard');
    expect(text('.breadcrumb-item')).toEqual(['Home', 'Dashboard']);
    expect(text('h1')[0]).toMatch(/^Good (morning|afternoon|evening), Sara! /);
    expect(tabs()).toEqual(['Overview*', 'Action Items', 'Deans']);
    expect(text('.dp__title')).toEqual(['My Actions', 'Team Activity', 'Recent Items']);
    expect(el().querySelectorAll('.dash-grid--2 > app-widget-host').length).withContext('two 2-wide widgets share a row').toBe(2);
  });

  it('a tab change keeps the page and makes one request', async () => {
    await open('/dashboard', [OVERVIEW, ACTIONS]);
    await answer(OVERVIEW);
    (el().querySelectorAll('app-dash-tabs a')[1] as HTMLElement).click();
    await render();
    const request = await answer(ACTIONS);
    expect(request.request.urlWithParams).not.toContain('?');
    expect(TestBed.inject(Router).url).toBe(`/dashboard/${ACTIONS.id}`);
    expect(tabs()).toEqual(['Overview', 'Action Items*']);
    expect(text('h1')).toEqual(['Action Items']);
    expect(text('.page-header__subtitle')).toEqual(['About Action Items']);
    expect(text('.breadcrumb-item')).toEqual(['Home', 'Dashboard', 'Action Items']);
  });

  it('the old addresses become the standard dashboard\'s own, without another request', async () => {
    await open('/dashboard/actions', [OVERVIEW, ACTIONS]);
    await answer(ACTIONS);
    expect(TestBed.inject(Router).url).toBe(`/dashboard/${ACTIONS.id}`);
    await harness.navigateByUrl('/dashboard/strategy');
    await render();
    expect(state()).withContext('not assigned any more').toContain('not found');
  });

  it('an id in capitals is the same dashboard', async () => {
    await open(`/dashboard/${CUSTOM.id.toUpperCase()}`, [OVERVIEW, CUSTOM]);
    await answer(CUSTOM);
    expect(tabs()).toEqual(['Overview', 'Deans*']);
  });

  it('a link to a dashboard that is not assigned says so and loads nothing; the tabs lead back', async () => {
    await open(`/dashboard/${id(9)}`, [OVERVIEW]);
    expect(state()).toContain('not found');
    expect(tabs()).toEqual(['Overview']);
    expect(el().querySelector('.dash-state a')!.getAttribute('href')).toBe('/dashboard');
  });

  it('a dashboard without a widget for the user has no tab and never comes first; its link says there is nothing', async () => {
    await open('/dashboard', [NOTHING, CUSTOM]);
    await answer(CUSTOM);
    expect(tabs()).toEqual(['Deans*']);
    await harness.navigateByUrl(`/dashboard/${NOTHING.id}`);
    await render();
    expect(state()).toContain('nothing on this dashboard that you can see');
  });

  it('a user without dashboards gets an empty state, not an error, and may still create an action', async () => {
    await open('/dashboard', []);
    expect(state()).toContain('You have no dashboards yet');
    expect(el().querySelector('.dash-state--bad')).toBeNull();
    expect(text('app-new-action-button')).toEqual(['New Action']);
  });

  it('the dashboards could not be loaded: the reason once, on the page, and Try again', async () => {
    await open('/dashboard', 'fail');
    expect(state()).toBe('No connection.');
    el().querySelector<HTMLElement>('.dash-state button')!.click();
    one('/dashboards/mine').flush({ success: true, data: [CUSTOM] });
    await render();
    await answer(CUSTOM);
    expect(text('.dp__title').length).toBe(2);
    await new Promise(r => setTimeout(r));
    expect(toasts).toEqual([]);
  });

  describe('a load failure', () => {
    it('of the whole dashboard is one message with Try again', async () => {
      await open('/dashboard', [CUSTOM]);
      one(/\/data$/).flush({ success: false }, { status: 500, statusText: 'x' });
      await render();
      expect(state()).toBe('This dashboard could not be loaded.');
      expect(el().querySelector('app-widget-host')).toBeNull();
      el().querySelector<HTMLElement>('.dash-state button')!.click();
      await render();
      await answer(CUSTOM);
      expect(text('.dp__title').length).toBe(2);
      await new Promise(r => setTimeout(r));
      expect(toasts).toEqual([]);
    });

    it('of one widget stays in that widget, whose Try again loads it alone', async () => {
      await open('/dashboard', [CUSTOM]);
      const failed = dataOf(CUSTOM).widgets.map((w, i) => i === 0 ? { ...w, data: undefined, failed: true } : w);
      await answer(CUSTOM, { widgets: failed });
      expect(text('app-widget-status p')).toEqual(['Action items could not be loaded.']);
      expect(el().querySelectorAll('.rb-row').length).toBeGreaterThan(0);
      el().querySelector<HTMLElement>('app-widget-status button')!.click();
      await render();
      one(`/dashboards/${CUSTOM.id}/widgets/${CUSTOM.widgets[0].id}/data`).flush({ success: true, data: dataOf(CUSTOM).widgets[0] });
      await render();
      expect(el().querySelector('app-widget-status p')).toBeNull();
      expect(el().querySelectorAll('canvas').length).toBe(1);
    });

    it('of every widget is said once', async () => {
      await open('/dashboard', [CUSTOM]);
      await answer(CUSTOM, { widgets: dataOf(CUSTOM).widgets.map(w => ({ ...w, data: undefined, failed: true })) });
      expect(state()).toBe('This dashboard could not be loaded.');
      expect(el().querySelector('app-widget-host')).toBeNull();
    });

    it('because it is not assigned any more: the tabs are loaded again and it is not found', async () => {
      await open(`/dashboard/${CUSTOM.id}`, [OVERVIEW, CUSTOM]);
      one(/\/data$/).flush({ success: false, message: 'Dashboard not found.' }, { status: 404, statusText: 'x' });
      one('/dashboards/mine').flush({ success: true, data: [OVERVIEW] });
      await render();
      expect(state()).toContain('This dashboard was not found');
      expect(tabs()).toEqual(['Overview']);
    });
  });

  it('a layout changed since the tabs were loaded is taken over', async () => {
    const later = { ...CUSTOM, widgets: [...CUSTOM.widgets, widget('actions.by-age', 1)] };
    await open('/dashboard', [CUSTOM]);
    await answer(CUSTOM, dataOf(later));
    one('/dashboards/mine').flush({ success: true, data: [later] });
    await render();
    await answer(later);
    expect(text('.dp__title')).toContain('Open by age');
  });

  describe('the year', () => {
    it('is offered when a widget measures it, sent with the request, and loads the dashboard again', async () => {
      const year = new Date().getFullYear();
      await open('/dashboard', [STRATEGY, CUSTOM]);
      await answer(STRATEGY, {}, `?year=${year}`);
      await choose('Year', String(year - 1));
      await answer(STRATEGY, {}, `?year=${year - 1}`);
      await harness.navigateByUrl(`/dashboard/${CUSTOM.id}`);
      await render();
      await answer(CUSTOM);
      expect(el().querySelector('select')).withContext('no widget takes a year').toBeNull();
    });

    it('WO-2026-12 F-8: lives in the address — another year is written there, the current one is not', async () => {
      const year = new Date().getFullYear();
      await open(`/dashboard/${STRATEGY.id}?year=${year - 1}`, [STRATEGY]);
      await answer(STRATEGY, {}, `?year=${year - 1}`);
      expect(el().querySelector<HTMLSelectElement>('select[aria-label^="Year"]')!.selectedOptions[0].textContent!.trim()).toBe(String(year - 1));
      await choose('Year', String(year));
      await answer(STRATEGY, {}, `?year=${year}`);
      expect(TestBed.inject(Router).url).toBe(`/dashboard/${STRATEGY.id}`);
      await choose('Year', String(year + 1));
      await answer(STRATEGY, {}, `?year=${year + 1}`);
      expect(TestBed.inject(Router).url).toBe(`/dashboard/${STRATEGY.id}?year=${year + 1}`);
    });

    it('WO-2026-12 F-8: a year the dashboard does not offer is left out, and said', async () => {
      const year = new Date().getFullYear();
      await open(`/dashboard/${STRATEGY.id}?year=1999`, [STRATEGY]);
      await answer(STRATEGY, {}, `?year=${year}`);
      expect(TestBed.inject(Router).url).toBe(`/dashboard/${STRATEGY.id}`);
      expect(text('.dash-note')).toEqual(['"1999" is not a year this dashboard offers.']);
    });
  });

  describe('the workspace', () => {
    const WA = 'd3000000-0000-4000-8000-0000000000a1';
    const WB = 'd3000000-0000-4000-8000-0000000000b1';
    const workspaces: DashboardWorkspaceOption[] = [{ id: WA, title: 'Library' }, { id: WB, title: 'Finance' }];

    it('is offered only when the dashboard covers more than one; one is named (WO-2026-15 DB-1)', async () => {
      await open('/dashboard', [CUSTOM]);
      await answer(CUSTOM, { workspaces: workspaces.slice(0, 1) });
      expect(el().querySelector('select')).toBeNull();
      expect(text('#fb-workspace-one')).toEqual(['Workspace Library']);
    });

    it('narrows the figures and their lists, and starts over on another dashboard', async () => {
      await open('/dashboard', [CUSTOM, ACTIONS]);
      await answer(CUSTOM, { workspaces });
      await choose('Workspace', 'Finance');
      await answer(CUSTOM, { workspaces }, `?workspaceId=${WB}`);
      expect(el().querySelector<HTMLSelectElement>('select')!.value).toBe(WB);

      el().querySelector<HTMLElement>('.rb-row')!.click();
      await render();
      const list = one(/\/widgets\/w-actions\.by-tag\/items\?/);
      expect(list.request.params.get('workspaceId')).toBe(WB);
      list.flush({ success: true, data: { items: [], totalCount: 0 } });

      (el().querySelectorAll('app-dash-tabs a')[1] as HTMLElement).click();
      await render();
      await answer(ACTIONS, { workspaces });
      expect(el().querySelector<HTMLSelectElement>('select')!.value).toBe('');
      expect(el().querySelector('.dd')).withContext('the drawer closes with its dashboard').toBeNull();
    });

    it('a list that names its own workspace keeps it', async () => {
      await open('/dashboard', [ACTIONS]);
      await answer(ACTIONS, { workspaces });
      await choose('Workspace', 'Finance');
      await answer(ACTIONS, { workspaces }, `?workspaceId=${WB}`);
      el().querySelector<HTMLElement>('.rb-row')!.click();
      await render();
      const list = one(/\/items\?/);
      expect(list.request.params.get('workspaceId')).toBe('W0');
      list.flush({ success: true, data: { items: [], totalCount: 0 } });
    });
  });

  describe('WO-2026-15 DB-2: the strategy widgets follow the workspace', () => {
    let fx: Db2Fixtures;
    beforeEach(() => fx = db2());
    const FIN = 'db200000-0000-4000-8000-000000000001';

    it('the Strategy dashboard offers the workspaces, sends the one chosen and carries no "not filtered" note', async () => {
      await open(`/dashboard/${fx.viewStrategy.id}`, [fx.viewStrategy]);
      one(new RegExp(`/dashboards/${fx.viewStrategy.id}/data\\?year=`)).flush({ success: true, data: { ...fx.dataStrategyTwo,
        widgets: fx.dataStrategyTwo.widgets.map(w => ({ ...w, data: WIDGET_DATA[w.widgetKey] })) } });
      await render();
      const picker = el().querySelector<HTMLSelectElement>('app-dashboard-filter-bar #fb-workspace')!;
      expect([...picker.options].map(o => o.textContent!.trim())).toEqual(['All workspaces', 'Finance Office', 'HR Office']);
      expect(text('.dp__note, .wh__note')).toEqual([]);
      await choose('Workspace', 'Finance Office');
      const r = one(new RegExp(`/dashboards/${fx.viewStrategy.id}/data\\?`));
      expect(r.request.params.get('workspaceId')).toBe(FIN);
      r.flush({ success: true, data: fx.dataStrategyNone });
      await render();
      // Q11: one sentence for the whole strategy group — the stat row's zeros give way too — never everything.
      expect(text('.dash-state p')).toEqual(['No strategy is linked to the selected workspaces.']);
      expect(el().querySelectorAll('app-widget-host').length).toBe(0);
      expect(el().querySelector('.dash-state a')).withContext('no "Go to Strategy": the link is a workspace setting').toBeNull();
    });

    it('unlinked and nothing in scope: the usual message, as before', async () => {
      await open(`/dashboard/${fx.viewStrategy.id}`, [fx.viewStrategy]);
      const empty = fx.unlinkedEmpty;
      const slice: Record<string, unknown> = {
        'strategy.stats': empty, 'strategy.kpi-health': { year: empty.year, avgAchievement: null, kpiRows: [] },
        'strategy.objectives-ranked': { year: empty.year, objectiveRows: [], kpiRows: [] }, 'strategy.kpis-weakest': { year: empty.year, kpiRows: [] },
        'strategy.projects': { projectRows: [] }, 'strategy.plans': { planRows: [] },
      };
      one(new RegExp(`/dashboards/${fx.viewStrategy.id}/data\\?year=`)).flush({ success: true, data: { ...fx.dataStrategyTwo, workspaces: [],
        widgets: fx.dataStrategyTwo.widgets.map(w => ({ ...w, data: slice[w.widgetKey] })) } });
      await render();
      expect(text('.dash-state p')).toEqual(['There are no strategic plans in your scope yet.']);
      expect(el().querySelectorAll('app-widget-host').length).withContext('the stat row keeps its zeros').toBe(1);
    });
  });

  describe('WO-2026-15 DB-1: the workspace in the filter bar, remembered per dashboard', () => {
    let fx: Db1Fixtures;
    let FIN: string, RES: string;
    const MADE_UP = 'db100000-0000-4000-8000-0000000000ff';
    beforeEach(() => {
      fx = db1();
      [FIN, RES] = fx.workspacesTwo.map(w => w.id);
    });

    /** The answer for a fixture's data, with each widget's sample figures. */
    async function reply(d: DashboardData): Promise<TestRequest> {
      const request = one(new RegExp(`/dashboards/${d.dashboardId}/data(\\?|$)`));
      request.flush({ success: true, data: { ...d, widgets: d.widgets.map(w => ({ ...w, data: WIDGET_DATA[w.widgetKey] })) } });
      await render();
      return request;
    }
    const url = () => TestBed.inject(Router).url;
    const picker = () => el().querySelector<HTMLSelectElement>('app-dashboard-filter-bar #fb-workspace');
    const relationNotes = () => text('.dp__note, .wh__note');
    const remember = (user: string, choices: Record<string, string>) =>
      sessionStorage.setItem(DASHBOARD_WORKSPACE_MEMORY_KEY, JSON.stringify({ user, choices }));
    const remembered = () => JSON.parse(sessionStorage.getItem(DASHBOARD_WORKSPACE_MEMORY_KEY) ?? 'null')?.choices ?? null;
    const tab = async (n: number) => { (el().querySelectorAll('app-dash-tabs a')[n] as HTMLElement).click(); await render(); };

    it('two or more: a selector in the filter bar, "All workspaces" first — none in the header, no time or Refresh without the context', async () => {
      await open(`/dashboard/${fx.viewActions.id}`, [fx.viewActions]);
      await reply(fx.dataActionsTwo);
      expect([...picker()!.options].map(o => o.textContent!.trim())).toEqual(['All workspaces', 'Finance Office', 'Research <Office>']);
      expect(picker()!.value).toBe('');
      expect(el().querySelector('app-page-header select')).toBeNull();
      expect(el().querySelector('app-dashboard-filter-bar #fb-refresh, app-dashboard-filter-bar .fb-asof')).toBeNull();
    });

    it('one: named as text, nothing to remember', async () => {
      await open(`/dashboard/${fx.viewActions.id}`, [fx.viewActions]);
      await reply(fx.dataActionsOne);
      expect(picker()).toBeNull();
      expect(text('#fb-workspace-one')).toEqual(['Workspace Finance Office']);
      expect(remembered()).toBeNull();
    });

    it('none offered: no filter bar and no notes', async () => {
      await open(`/dashboard/${fx.viewStrategy.id}`, [fx.viewStrategy]);
      await reply(fx.dataStrategy);
      expect(el().querySelector('app-dashboard-filter-bar')).toBeNull();
      expect(relationNotes()).toEqual([]);
    });

    it('since DB-2 the strategy widgets follow too: a mixed dashboard carries no note — chosen or named', async () => {
      await open(`/dashboard/${fx.viewMixed.id}`, [fx.viewMixed]);
      await reply(fx.dataMixedTwo);
      expect(fx.viewMixed.widgets.map(w => w.workspaceFilter)).toEqual(['follows', 'follows', 'follows', 'follows']);
      expect(relationNotes()).toEqual([]);
      await choose('Workspace', 'Finance Office');
      await reply(fx.dataMixedOne);
      expect(text('#fb-workspace-one')).toEqual(['Workspace Finance Office']);
      expect(relationNotes()).toEqual([]);
    });

    it('the choice lives in the address and comes back to its dashboard — another dashboard keeps its own; "All" is a choice too', async () => {
      await open(`/dashboard/${fx.viewActions.id}`, [fx.viewActions, fx.viewMixed]);
      await reply(fx.dataActionsTwo);
      await choose('Workspace', 'Research <Office>');
      let r = await reply(fx.dataActionsTwo);
      expect(r.request.params.get('workspaceId')).toBe(RES);
      expect(url()).toBe(`/dashboard/${fx.viewActions.id}?ws=${RES}`);

      await tab(1);
      r = await reply(fx.dataMixedTwo);
      expect(r.request.params.has('workspaceId')).withContext('nothing chosen on this one').toBeFalse();
      expect(picker()!.value).toBe('');

      await tab(0);
      r = await reply(fx.dataActionsTwo);
      expect(r.request.params.get('workspaceId')).withContext('one request, already for the choice').toBe(RES);
      expect(url()).toBe(`/dashboard/${fx.viewActions.id}?ws=${RES}`);
      expect(picker()!.value).toBe(RES);

      await choose('Workspace', 'All workspaces');
      await reply(fx.dataActionsTwo);
      await tab(1);
      await reply(fx.dataMixedTwo);
      await tab(0);
      r = await reply(fx.dataActionsTwo);
      expect(r.request.params.has('workspaceId')).toBeFalse();
      expect(url()).toBe(`/dashboard/${fx.viewActions.id}`);
    });

    it('a page opened anew takes the session\'s choice; the address wins over it, and ?workspaceId= becomes ws', async () => {
      remember('u1', { [fx.viewActions.id]: RES });
      await open(`/dashboard/${fx.viewActions.id}`, [fx.viewActions]);
      let r = await reply(fx.dataActionsTwo);
      expect(r.request.params.get('workspaceId')).toBe(RES);
      expect(url()).toBe(`/dashboard/${fx.viewActions.id}?ws=${RES}`);

      await harness.navigateByUrl(`/dashboard/${fx.viewActions.id}?workspaceId=${FIN}`);
      await render();
      r = await reply(fx.dataActionsTwo);
      expect(r.request.params.get('workspaceId')).toBe(FIN);
      expect(url()).toBe(`/dashboard/${fx.viewActions.id}?ws=${FIN}`);
      expect(remembered()).toEqual({ [fx.viewActions.id]: FIN });
    });

    it('another user\'s choice in this browser is not used', async () => {
      remember('u2', { [fx.viewActions.id]: RES });
      await open(`/dashboard/${fx.viewActions.id}`, [fx.viewActions]);
      const r = await reply(fx.dataActionsTwo);
      expect(r.request.params.has('workspaceId')).toBeFalse();
      expect(url()).toBe(`/dashboard/${fx.viewActions.id}`);
    });

    for (const via of ['the address', 'the session'] as const) {
      it(`a workspace the dashboard does not offer (unknown or hidden alike), from ${via}, is left out, said and forgotten`, async () => {
        if (via === 'the session') remember('u1', { [fx.viewActions.id]: MADE_UP });
        await open(`/dashboard/${fx.viewActions.id}${via === 'the address' ? `?ws=${MADE_UP}` : ''}`, [fx.viewActions]);
        let r = await reply(fx.dataActionsTwo);
        expect(r.request.params.get('workspaceId')).toBe(MADE_UP);
        r = await reply(fx.dataActionsTwo);
        expect(r.request.params.has('workspaceId')).toBeFalse();
        expect(url()).toBe(`/dashboard/${fx.viewActions.id}`);
        expect(text('.dash-note')).toEqual(['The workspace in the address is not one this dashboard offers you, so it was left out.']);
        expect(picker()!.value).toBe('');
        expect(remembered()).toEqual({ [fx.viewActions.id]: '' });
        expect(el().textContent).not.toContain(MADE_UP);
      });
    }
  });

  it('nothing to report on: the panels give way to one message, the figures stay', async () => {
    await open('/dashboard', [ACTIONS]);
    await answer(ACTIONS, { widgets: [
      { widgetId: 'w-actions.stats', widgetKey: 'actions.stats', settings: {}, failed: false, data: { total: 0 } },
      { widgetId: 'w-actions.status', widgetKey: 'actions.status', settings: {}, failed: false, data: { total: 0, byStatus: [] } },
      { widgetId: 'w-actions.by-workspace', widgetKey: 'actions.by-workspace', settings: {}, failed: false, data: { byWorkspace: [] } }] });
    expect(text('.dash-state p')).toEqual(['No action items to report on yet.']);
    expect(text('.dp__title')).toEqual([]);
    expect(el().querySelectorAll('app-dash-stat').length).toBe(7);
  });

  describe('New Action', () => {
    it('is on every dashboard for people who may create action items, and in Recent Items when it is empty', async () => {
      await open('/dashboard', [OVERVIEW, CUSTOM]);
      await answer(OVERVIEW, { widgets: dataOf(OVERVIEW).widgets.map(w => w.widgetKey === 'actions.recent' ? { ...w, data: { items: [] } } : w) });
      expect(text('app-new-action-button')).toEqual(['New Action', 'New Action']);
      await harness.navigateByUrl(`/dashboard/${CUSTOM.id}`);
      await render();
      await answer(CUSTOM);
      expect(text('app-new-action-button')).toEqual(['New Action']);
    });

    it('is not there for others', async () => {
      canCreate = false;
      await open('/dashboard', [CUSTOM]);
      await answer(CUSTOM);
      expect(text('app-new-action-button')).toEqual(['']);
    });

    it('opens the drawer, loads the workspaces then, and the new item shows at once', async () => {
      await open('/dashboard', [CUSTOM]);
      await answer(CUSTOM);
      const button = el().querySelector<HTMLButtonElement>('app-new-action-button button')!;
      button.click();
      await render();
      one('/workspaces').flush({ success: true, data: [] });
      const drawer = el().querySelector('app-new-action-drawer')!;
      expect(drawer.querySelector('.offcanvas.show')).not.toBeNull();
      expect(button.disabled).toBeTrue();

      harness.fixture.debugElement.query(d => d.name === 'app-new-action-drawer').triggerEventHandler('created');
      await render();
      expect(el().querySelector('.ds__skel, .chart-skel')).withContext('the figures stay until the new ones arrive').toBeNull();
      await answer(CUSTOM);

      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
      await render();
      expect(drawer.querySelector('.offcanvas.show')).toBeNull();
      expect(document.activeElement).toBe(button);
    });
  });
});
