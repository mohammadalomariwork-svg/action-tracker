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
import { DashboardData, DashboardDataContext, DashboardView } from '../../../models/dashboard-widget.model';
import { ThemeService } from '../../../services/theme.service';
import { f8 } from '../../../shared/testing/f8-fixtures';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { WIDGET_DATA } from '../widgets/testing/widget-test-data';
import { DashboardViewComponent } from './dashboard-view.component';
import { DASHBOARD_WORKSPACE_MEMORY_KEY } from './dashboard-workspace-memory';
import { dashboardMatcher } from './dashboard.matcher';

@Component({ standalone: true, template: 'elsewhere' })
class ElsewhereComponent {}

const WS  = 'f8000000-0000-4000-8000-000000000001';
const WS2 = 'f8000000-0000-4000-8000-000000000002';
const A1  = 'f8000000-0000-4000-8000-0000000000a1';
const A2  = 'f8000000-0000-4000-8000-0000000000a2';
const B1  = 'f8000000-0000-4000-8000-0000000000b1';
const D0  = 'f8000000-0000-4000-8000-0000000000d0';
const D1  = 'f8000000-0000-4000-8000-0000000000d1';
const D2  = 'f8000000-0000-4000-8000-0000000000d2';
const D3  = 'f8000000-0000-4000-8000-0000000000d3';
const D4  = 'f8000000-0000-4000-8000-0000000000d4';

/**
 * WO-2026-12 F-8 on the dashboard page: the address is the request, the filter bar, the pickers, the breadcrumb, the
 * drills between dashboards, Print and the drawer's lists — each through the page, as a user meets them.
 */
describe('DashboardViewComponent — dashboard context (WO-2026-12 F-8)', () => {
  let fx: ReturnType<typeof f8>;
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  let navigate: jasmine.Spy;
  let mine: DashboardView[];

  beforeEach(() => {
    sessionStorage.removeItem(DASHBOARD_WORKSPACE_MEMORY_KEY);   // WO-2026-15 DB-1: no choice of another spec's
    fx = f8();
    mine = [fx.viewPlain, fx.viewPortfolio, fx.viewDepartment, fx.viewProject, fx.viewTracker];
    TestBed.configureTestingModule({ providers: [
      provideRouter([{ matcher: dashboardMatcher, component: DashboardViewComponent }, { path: '**', component: ElsewhereComponent }]),
      provideHttpClient(withInterceptors([errorInterceptor])), provideHttpClientTesting(),
      { provide: AuthService, useValue: { currentUser$: of({ userId: 'u1', displayName: 'Sara Khalil', roles: [] }) } },
      { provide: ToastService, useValue: { error: () => {}, success: () => {}, info: () => {} } },
      { provide: PermissionStateService, useValue: { permissions$: of([]), hasPermission: () => false } },
    ] });
    http = TestBed.inject(HttpTestingController);
    navigate = spyOn(TestBed.inject(Router), 'navigate').and.callThrough();
  });
  afterEach(() => http.verify());

  const el = () => harness.routeNativeElement as HTMLElement;
  const url = () => TestBed.inject(Router).url;
  const text = (sel: string) => [...el().querySelectorAll(sel)].map(e => e.textContent!.replace(/\s+/g, ' ').trim());
  const render = async () => { harness.detectChanges(); await harness.fixture.whenStable(); harness.detectChanges(); };
  const lastExtras = () => navigate.calls.mostRecent().args[1] as { replaceUrl?: boolean; queryParams?: Record<string, string> };

  async function open(address: string): Promise<void> {
    harness = await RouterTestingHarness.create(address);
    http.expectOne(r => r.url.endsWith('/dashboards/mine')).flush({ success: true, data: mine });
    await render();
  }

  /** The one data request of `view`; answered with the widgets' figures and `context`. */
  async function answer(view: DashboardView, context?: DashboardDataContext, over: Partial<DashboardData> = {}): Promise<TestRequest> {
    const request = http.expectOne(r => r.url.endsWith(`/dashboards/${view.id}/data`));
    const data: DashboardData = {
      dashboardId: view.id, year: 2026, workspaces: fx.workspaces,
      widgets: view.widgets.map(w => ({ widgetId: w.id, widgetKey: w.widgetKey, settings: {}, data: WIDGET_DATA[w.widgetKey], failed: false })),
      context, ...over,
    };
    request.flush({ success: true, data });
    await render();
    return request;
  }
  const params = (request: TestRequest) => Object.fromEntries(request.request.params.keys().map(k => [k, request.request.params.get(k)]));

  async function select(selector: string, value: string): Promise<void> {
    const box = el().querySelector<HTMLSelectElement>(selector)!;
    box.value = value;
    box.dispatchEvent(new Event('change'));
    await render();
  }
  async function click(selector: string, label?: string): Promise<void> {
    const found = [...el().querySelectorAll<HTMLElement>(selector)].find(b => label === undefined || b.textContent!.trim() === label);
    expect(found).withContext(`${selector} ${label ?? ''}`).toBeDefined();
    found!.click();
    await render();
  }
  const body = () => harness.fixture.debugElement.query(d => d.name === 'app-dashboard-body');

  describe('the address is the request', () => {
    it('each value goes to the API under its name; the filter bar, the workspace and the print header show it', async () => {
      await open(`/dashboard/${D1}?ws=${WS}&dept=${A1}&type=Strategic&rag=Red&period=thisYear`);
      const request = await answer(fx.viewPortfolio, {
        ...fx.contextDepartment, projectType: 'Strategic', rag: 'Red', period: 'thisYear', periodFrom: '2026-01-01', periodTo: '2026-12-31',
      });
      expect(params(request)).toEqual({ workspaceId: WS, departmentId: A1, projectType: 'Strategic', rag: 'Red', period: 'thisYear' });
      expect(url()).toBe(`/dashboard/${D1}?ws=${WS}&dept=${A1}&type=Strategic&rag=Red&period=thisYear`);
      expect(navigate).withContext('an address already as the page writes it is left alone').not.toHaveBeenCalled();

      expect(text('.fb-dept[aria-pressed="true"]')).toEqual(['Academic <Affairs>']);
      expect(el().querySelector<HTMLSelectElement>('#fb-type')!.value).toBe('Strategic');
      expect(el().querySelector<HTMLSelectElement>('#fb-rag')!.value).toBe('Red');
      expect(el().querySelector<HTMLSelectElement>('#fb-period')!.value).toBe('thisYear');
      expect(el().querySelector<HTMLSelectElement>('select[aria-label^="Workspace"]')!.value).toBe(WS);
      expect(text('#fb-period-days')).toEqual(['1 Jan 2026 – 31 Dec 2026']);
      expect(text('.breadcrumb-item')).toEqual(['Home', 'Dashboard', 'Office portfolio', 'Academic <Affairs>']);
      expect([...el().querySelectorAll('.breadcrumb-item a')].map(a => a.getAttribute('href')))
        .withContext('the dashboard\'s step leads to it without the department')
        .toEqual(['/dashboard', '/dashboard', `/dashboard/${D1}?ws=${WS}&type=Strategic&rag=Red&period=thisYear`]);
      expect(text('.dash-print-head span')).toEqual([
        'Workspace: Office of the <President>', 'Department: Academic <Affairs>', 'Type: Strategic', 'RAG: Red',
        'Period: This year (1 Jan 2026 – 31 Dec 2026)', jasmine.stringMatching(/^Data as of 9 Dec 2026, \d\d:\d\d$/) as unknown as string,
      ]);
    });

    it('a filter replaces the history entry, a department adds one; each change is one request', async () => {
      await open(`/dashboard/${D1}`);
      expect(params(await answer(fx.viewPortfolio, fx.contextReady))).toEqual({});
      expect(text('.dash-print-head span')).toContain('Period: This quarter (1 Oct 2026 – 31 Dec 2026)');

      await select('#fb-rag', 'Amber');
      expect(lastExtras()).toEqual(jasmine.objectContaining({ replaceUrl: true, queryParams: { rag: 'Amber' } }));
      expect(params(await answer(fx.viewPortfolio, { ...fx.contextReady, rag: 'Amber' }))).toEqual({ rag: 'Amber' });

      await click('.fb-dept', 'Finance');
      expect(lastExtras()).toEqual(jasmine.objectContaining({ replaceUrl: false, queryParams: { dept: A2, rag: 'Amber' } }));
      expect(params(await answer(fx.viewPortfolio, fx.contextReady))).toEqual({ departmentId: A2, rag: 'Amber' });

      await click('.fb-dept', 'Office of the <President>');
      expect(url()).toBe(`/dashboard/${D1}?dept=other&rag=Amber`);
      expect(params(await answer(fx.viewPortfolio, fx.contextOther))).toEqual({ departmentId: 'other', rag: 'Amber' });

      await select('#fb-period', 'thisMonth');
      expect(lastExtras().replaceUrl).toBeTrue();
      expect(params(await answer(fx.viewPortfolio, fx.contextOther))).toEqual({ departmentId: 'other', rag: 'Amber', period: 'thisMonth' });
      await select('#fb-period', 'thisQuarter');
      expect(url()).withContext('the default period is not written').toBe(`/dashboard/${D1}?dept=other&rag=Amber`);
      expect(params(await answer(fx.viewPortfolio, fx.contextOther))).toEqual({ departmentId: 'other', rag: 'Amber' });
    });

    it('a range of days from the filter bar: checked before anything is asked, then written and sent', async () => {
      await open(`/dashboard/${D1}`);
      await answer(fx.viewPortfolio, fx.contextReady);
      await select('#fb-period', 'custom');
      const set = async (sel: string, value: string) => {
        const input = el().querySelector<HTMLInputElement>(sel)!;
        input.value = value;
        input.dispatchEvent(new Event('input'));
        await render();
      };
      await set('#fb-from', '2024-02-29');
      await set('#fb-to', '2027-02-28');
      await click('.fb-range button[type=submit]');
      expect(text('#fb-range-error')).toEqual(['A period can be at most 3 years long.']);
      expect(url()).toBe(`/dashboard/${D1}`);
      await set('#fb-to', '2027-02-27');
      await click('.fb-range button[type=submit]');
      expect(url()).toBe(`/dashboard/${D1}?period=2024-02-29..2027-02-27`);
      expect(lastExtras().replaceUrl).toBeTrue();
      expect(params(await answer(fx.viewPortfolio, {
        ...fx.contextReady, period: '2024-02-29..2027-02-27', periodFrom: '2024-02-29', periodTo: '2027-02-27',
      }))).toEqual({ period: '2024-02-29..2027-02-27' });
      expect(el().querySelector<HTMLSelectElement>('#fb-period')!.value).toBe('custom');
      expect(el().querySelector<HTMLInputElement>('#fb-from')!.value).toBe('2024-02-29');
      expect(text('.dash-print-head span')).withContext('a range is its days, once').toContain('Period: 29 Feb 2024 – 27 Feb 2027');
    });

    it('a refused range leaves the period of the address as it was', async () => {
      await open(`/dashboard/${D1}?period=thisYear`);
      await answer(fx.viewPortfolio, { ...fx.contextReady, period: 'thisYear', periodFrom: '2026-01-01', periodTo: '2026-12-31' });
      await select('#fb-period', 'custom');
      for (const [sel, value] of [['#fb-from', '2026-03-31'], ['#fb-to', '2026-03-01']]) {
        const input = el().querySelector<HTMLInputElement>(sel)!;
        input.value = value;
        input.dispatchEvent(new Event('input'));
      }
      await render();
      const before = navigate.calls.count();
      await click('.fb-range button[type=submit]');
      expect(text('#fb-range-error')).toEqual(['A period cannot end before it starts.']);
      expect(navigate.calls.count()).withContext('nothing written').toBe(before);
      expect(url()).toBe(`/dashboard/${D1}?period=thisYear`);
    });

    it('another workspace leaves the department and the project out', async () => {
      await open(`/dashboard/${D1}?ws=${WS}&dept=${A1}&project=${B1}`);
      await answer(fx.viewPortfolio, fx.contextProject);
      await select('select[aria-label^="Workspace"]', WS2);
      expect(url()).toBe(`/dashboard/${D1}?ws=${WS2}`);
      expect(lastExtras().replaceUrl).toBeTrue();
      expect(params(await answer(fx.viewPortfolio, fx.contextNoOrgUnit))).toEqual({ workspaceId: WS2 });
      expect(text('.dash-note')).toEqual(['This workspace has no org unit yet.']);
    });

    it('another department leaves the project out', async () => {
      await open(`/dashboard/${D1}?ws=${WS}&dept=${A1}&project=${B1}`);
      await answer(fx.viewPortfolio, fx.contextProject);
      await click('.fb-dept', 'Finance');
      expect(url()).toBe(`/dashboard/${D1}?ws=${WS}&dept=${A2}`);
      expect(params(await answer(fx.viewPortfolio, fx.contextReady))).toEqual({ workspaceId: WS, departmentId: A2 });
    });

    it('a period longer than three years (29 February counted as the server does) or a day that does not exist is left out, and said', async () => {
      await open(`/dashboard/${D1}?period=2024-02-29..2027-02-28`);
      expect(params(await answer(fx.viewPortfolio, fx.contextReady))).toEqual({});
      expect(text('.dash-note')).toEqual(['A period can be at most 3 years long.']);
      await harness.navigateByUrl(`/dashboard/${D1}?period=2026-02-30..2026-03-31`);
      await render();
      expect(url()).toBe(`/dashboard/${D1}`);
      expect(text('.dash-note')).toEqual([
        '"2026-02-30..2026-03-31" is not a period. Use thisMonth, thisQuarter, thisYear or a range of days yyyy-MM-dd..yyyy-MM-dd.',
      ]);
    });

    it('values that are not ones are left out of the address and said — no refused request; a choice clears the notes', async () => {
      await open(`/dashboard/${D1}?ws=nope&dept=xyz&type=Bogus&rag=Pink&period=2026-12-31..2026-01-01&project=1&year=2025`);
      expect(params(await answer(fx.viewPortfolio, fx.contextReady))).toEqual({});
      expect(url()).toBe(`/dashboard/${D1}`);
      expect(lastExtras().replaceUrl).toBeTrue();
      expect(text('.dash-note')).toEqual([
        '"nope" is not a workspace.',
        '"xyz" is not a department. Use a department\'s id or "other".',
        '"1" is not a project.',
        '"Bogus" is not a project type. Use Operational or Strategic.',
        '"Pink" is not a RAG. Use Red, Amber, Green.',
        'A period cannot end before it starts.',
      ]);
      await select('#fb-rag', 'Green');
      await answer(fx.viewPortfolio, fx.contextReady);
      expect(text('.dash-note')).toEqual([]);
    });

    it('values in any case are written as the API takes them', async () => {
      await open(`/dashboard/${D1}?ws=${WS.toUpperCase()}&dept=${A1.toUpperCase()}&type=strategic&rag=RED&period=ThisMonth`);
      expect(params(await answer(fx.viewPortfolio, fx.contextReady)))
        .toEqual({ workspaceId: WS, departmentId: A1, projectType: 'Strategic', rag: 'Red', period: 'thisMonth' });
      expect(url()).toBe(`/dashboard/${D1}?ws=${WS}&dept=${A1}&type=Strategic&rag=Red&period=thisMonth`);
      expect(text('.dash-note')).toEqual([]);
      await harness.navigateByUrl(`/dashboard/${D1}?dept=Other`);
      await render();
      expect(url()).withContext('WO-2026-15 DB-1: the workspace chosen on this dashboard comes back').toBe(`/dashboard/${D1}?ws=${WS}&dept=other`);
      expect(params(await answer(fx.viewPortfolio, fx.contextOther))).toEqual({ workspaceId: WS, departmentId: 'other' });
    });

    it('a dashboard without the context ignores its values, silently: the same request as before F-8', async () => {
      await open(`/dashboard/${D0}?dept=${A1}&rag=Red&period=thisYear&project=${B1}&type=x`);
      const request = await answer(fx.viewPlain);
      expect(request.request.urlWithParams).toMatch(/\/data$/);
      expect(url()).toBe(`/dashboard/${D0}`);
      expect(text('.dash-note')).toEqual([]);
      expect(el().querySelector('.fb-depts, #fb-type, #fb-rag, #fb-period, .fb-asof, #fb-refresh'))
        .withContext('WO-2026-15 DB-1: the filter bar holds only the workspace').toBeNull();
      expect(el().querySelector('app-dashboard-filter-bar #fb-workspace')).not.toBeNull();
      expect(text('.breadcrumb-item')).toEqual(['Home', 'Dashboard', 'Action Items']);
    });

    it('a workspace the dashboard does not offer (unknown or hidden alike) is left out after the answer, and said', async () => {
      const unknown = 'f8000000-0000-4000-8000-00000000ffff';
      await open(`/dashboard/${D1}?ws=${unknown}`);
      expect(params(await answer(fx.viewPortfolio, fx.contextWorkspaceUnavailable))).toEqual({ workspaceId: unknown });
      expect(url()).toBe(`/dashboard/${D1}`);
      expect(params(await answer(fx.viewPortfolio, fx.contextChooseWorkspace))).toEqual({});
      expect(text('.dash-note')).toEqual(['The workspace in the address is not one this dashboard offers you, so it was left out.']);
    });

    it('an old address of a standard dashboard keeps its values', async () => {
      await open(`/dashboard/actions?ws=${WS}`);
      expect(params(await answer(fx.viewPlain))).toEqual({ workspaceId: WS });
      expect(url()).toBe(`/dashboard/${D0}?ws=${WS}`);
    });

    it('a dashboard that only requires a project uses the context too: no filter, "Data as of" and Refresh, the picker', async () => {
      const onlyProject: DashboardView = {
        ...fx.viewProject, context: { ...fx.viewProject.context!, filterBar: { departments: false, projectType: false, rag: false, period: false } },
      };
      mine = [onlyProject];
      await open(`/dashboard/${D3}?project=${B1.toUpperCase()}&rag=Red`);
      expect(params(await answer(onlyProject, fx.contextMissingProject))).toEqual({ projectId: B1, rag: 'Red' });
      expect(el().querySelectorAll('.fb-dept, #fb-type, #fb-rag, #fb-period').length).toBe(0);
      expect(el().querySelector('.fb-asof time')).not.toBeNull();
      expect(el().querySelector('#fb-refresh')).not.toBeNull();
      expect(text('.pk__title')).toEqual(['Choose a project']);
    });

    it('a start (root) that is not another of the viewer\'s dashboards is left out, silently', async () => {
      await open(`/dashboard/${D2}?dept=${A1}&root=${D2}`);
      await answer(fx.viewDepartment, fx.contextDepartment);
      expect(url()).toBe(`/dashboard/${D2}?dept=${A1}`);
      expect(text('.dash-note')).toEqual([]);
    });
  });

  describe('the filter bar', () => {
    it('follows the dashboard\'s switches: a required department has no "All departments"', async () => {
      await open(`/dashboard/${D2}?dept=${A1}`);
      await answer(fx.viewDepartment, fx.contextDepartment);
      expect(text('.fb-dept')).toEqual(['Academic <Affairs>', 'Finance', 'Office of the <President>']);
      expect(el().querySelector('#fb-type')).toBeNull();
      expect(el().querySelector('#fb-rag')).toBeNull();
      expect(el().querySelector('#fb-period')).not.toBeNull();
      await harness.navigateByUrl(`/dashboard/${D3}?project=${B1}`);
      await render();
      await answer(fx.viewProject, fx.contextProject);
      expect(el().querySelector('.fb-dept')).withContext('department tabs switched off').toBeNull();
      expect(el().querySelector('#fb-rag')).not.toBeNull();
    });

    it('Refresh keeps the figures until the new ones arrive', async () => {
      await open(`/dashboard/${D1}`);
      await answer(fx.viewPortfolio, fx.contextReady);
      await click('#fb-refresh');
      expect(el().querySelector<HTMLButtonElement>('#fb-refresh')!.disabled).toBeTrue();
      expect(el().querySelectorAll('app-widget-host').length).toBe(2);
      expect(el().querySelector('.ds__skel')).toBeNull();
      await answer(fx.viewPortfolio, { ...fx.contextReady, computedAt: '2026-12-09T08:15:00.000Z' });
      expect(el().querySelector<HTMLButtonElement>('#fb-refresh')!.disabled).toBeFalse();
      expect(el().querySelector('.fb-asof time')!.getAttribute('datetime')).toBe('2026-12-09T08:15:00.000Z');
    });
  });

  describe('the pickers', () => {
    it('a required department: the picker in place of the figures; a choice adds a history entry and loads them', async () => {
      await open(`/dashboard/${D2}`);
      const request = http.expectOne(r => r.url.endsWith(`/dashboards/${D2}/data`));
      request.flush({ success: true, data: fx.dataMissing });
      await render();
      expect(el().querySelector('app-dashboard-body')).toBeNull();
      expect(text('.pk__title')).toEqual(['Choose a department']);
      expect(el().querySelector('app-dashboard-filter-bar')).withContext('the filter bar stays above it').not.toBeNull();

      await click('.pk__choice', 'Finance');
      expect(lastExtras()).toEqual(jasmine.objectContaining({ replaceUrl: false, queryParams: { dept: A2 } }));
      expect(params(await answer(fx.viewDepartment, { ...fx.contextDepartment, departmentId: A2, departmentName: 'Finance' }))).toEqual({ departmentId: A2 });
      expect(el().querySelector('app-dashboard-picker')).toBeNull();
      expect(el().querySelectorAll('app-widget-host').length).toBe(2);
    });

    it('a required project: the picker lists the projects; a choice opens it', async () => {
      await open(`/dashboard/${D3}`);
      await answer(fx.viewProject, fx.contextMissingProject);
      expect(text('.pk__title')).toEqual(['Choose a project']);
      await click('.pk__choice .pk__code', 'PRJ-2026-071');
      expect(url()).toBe(`/dashboard/${D3}?project=${B1}`);
      expect(lastExtras().replaceUrl).withContext('a history entry').toBeFalse();
      expect(params(await answer(fx.viewProject, fx.contextProject))).toEqual({ projectId: B1 });
    });

    it('a workspace to choose: above the figures, and the choice is the workspace selector\'s', async () => {
      await open(`/dashboard/${D1}`);
      await answer(fx.viewPortfolio, fx.contextChooseWorkspace);
      expect(text('.pk__title')).toEqual(['Choose a workspace']);
      expect(el().querySelector('.pk--inline')).not.toBeNull();
      expect(el().querySelectorAll('app-widget-host').length).withContext('the figures stay').toBe(2);
      await click('.pk__choice', 'Digital Services');
      expect(url()).toBe(`/dashboard/${D1}?ws=${WS2}`);
      expect(params(await answer(fx.viewPortfolio, fx.contextReady))).toEqual({ workspaceId: WS2 });
      expect(el().querySelector('app-dashboard-picker')).toBeNull();
    });

    it('a department or project in the address that is not available: one sentence, no name, a way back', async () => {
      await open(`/dashboard/${D1}?dept=${A1}&project=${B1}`);
      await answer(fx.viewPortfolio, { ...fx.contextReady, departmentUnavailable: true, projectUnavailable: true });
      expect(text('#dash-dept-unavailable')).toEqual(['The department in the address is not available, so nothing is counted for it. Show all departments']);
      expect(text('#dash-project-unavailable')).toEqual(['The project in the address is not available, so nothing is counted for it. Show all projects']);
      expect(text('.breadcrumb-item')).withContext('no name, no step').toEqual(['Home', 'Dashboard', 'Office portfolio']);
      expect(text('.dash-print-head span')).not.toContain(jasmine.stringMatching(/^(Department|Project): (?!All)/) as unknown as string);

      await click('#dash-project-unavailable button');
      expect(url()).toBe(`/dashboard/${D1}?dept=${A1}`);
      await answer(fx.viewPortfolio, { ...fx.contextReady, departmentUnavailable: true });
      await click('#dash-dept-unavailable button');
      expect(url()).toBe(`/dashboard/${D1}`);
      await answer(fx.viewPortfolio, fx.contextReady);
    });
  });

  describe('the breadcrumb and the drills between dashboards', () => {
    it('after two drills: Dashboard › the start › the department › the project, each a link to its level', async () => {
      await open(`/dashboard/${D3}?ws=${WS}&dept=${A1}&project=${B1}&root=${D1}`);
      await answer(fx.viewProject, fx.contextProject);
      expect(text('.breadcrumb-item')).toEqual(['Home', 'Dashboard', 'Office portfolio', 'Academic <Affairs>', 'PRJ-2026-071 · Student <portal> renewal']);
      const links = [...el().querySelectorAll<HTMLAnchorElement>('.breadcrumb-item a')].map(a => a.getAttribute('href'));
      expect(links).toEqual(['/dashboard', '/dashboard', `/dashboard/${D1}?ws=${WS}`, `/dashboard/${D2}?ws=${WS}&dept=${A1}&root=${D1}`]);
      expect(el().querySelector('.breadcrumb-item.active')!.getAttribute('aria-current')).toBe('page');
    });

    it('a widget\'s department drill opens the target with the workspace and the period — not type or RAG', async () => {
      await open(`/dashboard/${D1}?ws=${WS}&type=Strategic&rag=Red&period=thisYear`);
      await answer(fx.viewPortfolio, fx.contextReady);
      body().triggerEventHandler('drill', { kind: 'dashboard', target: 'department', departmentId: A1.toUpperCase() });
      await render();
      expect(url()).toBe(`/dashboard/${D2}?ws=${WS}&dept=${A1}&period=thisYear&root=${D1}`);
      expect(lastExtras().replaceUrl).withContext('a history entry').toBeFalse();
      expect(params(await answer(fx.viewDepartment, fx.contextDepartment))).toEqual({ workspaceId: WS, departmentId: A1, period: 'thisYear' });
      expect(text('.breadcrumb-item')).toEqual(['Home', 'Dashboard', 'Office portfolio', 'Academic <Affairs>']);
    });

    it('a project drill without a project target opens the project page', async () => {
      await open(`/dashboard/${D4}`);
      await answer(fx.viewTracker, fx.contextReady);
      body().triggerEventHandler('drill', { kind: 'dashboard', target: 'project', projectId: B1 });
      await render();
      expect(url()).toBe(`/projects/${B1}`);
    });

    it('Open tracker: on a dashboard whose tracker the viewer has, with the department and the start', async () => {
      await open(`/dashboard/${D2}?dept=${A1}&period=thisMonth&root=${D1}`);
      await answer(fx.viewDepartment, fx.contextDepartment);
      expect(el().querySelector('#dash-open-tracker')!.getAttribute('aria-label')).toBe('Open tracker: Office action tracker');
      expect(el().querySelector('#dash-open-roadmap')).toBeNull();
      await click('#dash-open-tracker');
      expect(url()).toBe(`/dashboard/${D4}?dept=${A1}&period=thisMonth&root=${D1}`);
      await answer(fx.viewTracker, fx.contextDepartment);
      expect(el().querySelector('#dash-open-tracker')).withContext('the tracker names none').toBeNull();
    });

    it('a target that is the dashboard itself: no button, and a department drill filters it, keeping type and RAG', async () => {
      const self: DashboardView = { ...fx.viewPortfolio, context: { ...fx.viewPortfolio.context!, drillTargets: { department: D1, tracker: D1 } } };
      mine = [self];
      await open(`/dashboard/${D1}?type=Strategic&rag=Red`);
      await answer(self, fx.contextReady);
      expect(el().querySelector('#dash-open-tracker')).toBeNull();
      body().triggerEventHandler('drill', { kind: 'dashboard', target: 'department', departmentId: A2 });
      await render();
      expect(url()).toBe(`/dashboard/${D1}?dept=${A2}&type=Strategic&rag=Red`);
      expect(params(await answer(self, fx.contextReady))).toEqual({ departmentId: A2, projectType: 'Strategic', rag: 'Red' });
    });

    it('a target the viewer does not have: no button, and a department drill filters this dashboard', async () => {
      mine = [fx.viewPortfolio];
      await open(`/dashboard/${D1}`);
      await answer(fx.viewPortfolio, fx.contextReady);
      expect(el().querySelector('#dash-open-tracker')).toBeNull();
      body().triggerEventHandler('drill', { kind: 'dashboard', target: 'department', departmentId: A2 });
      await render();
      expect(url()).toBe(`/dashboard/${D1}?dept=${A2}`);
      await answer(fx.viewPortfolio, fx.contextReady);
    });
  });

  describe('Print', () => {
    let theme: ThemeService;
    let savedStorage: string | null;
    let savedAttr: string | null;
    beforeEach(() => {
      theme = TestBed.inject(ThemeService);
      savedStorage = localStorage.getItem('ku-theme');
      savedAttr = document.documentElement.getAttribute('data-theme');
    });
    afterEach(() => {
      if (savedStorage === null) localStorage.removeItem('ku-theme'); else localStorage.setItem('ku-theme', savedStorage);
      if (savedAttr === null) document.documentElement.removeAttribute('data-theme');
      else document.documentElement.setAttribute('data-theme', savedAttr);
    });
    const rules = () => document.head.querySelector('style[data-dashboard-print]')?.textContent ?? null;

    it('is on every dashboard, with the dashboard\'s paper; the rules leave with the page', async () => {
      await open(`/dashboard/${D0}`);
      await answer(fx.viewPlain);
      expect(el().querySelector('#dash-print')).not.toBeNull();
      expect(rules()).toContain('size: A4 landscape');
      await harness.navigateByUrl(`/dashboard/${D1}`);
      await render();
      await answer(fx.viewPortfolio, fx.contextReady);
      expect(rules()).toContain('size: A3 landscape');
      expect(document.head.querySelectorAll('style[data-dashboard-print]').length).toBe(1);
      await harness.navigateByUrl('/elsewhere');
      expect(rules()).toBeNull();
    });

    it('the button prints in light colours from the dark theme, and the dark theme comes back unsaved', async () => {
      theme.setTheme('dark');
      await open(`/dashboard/${D1}`);
      await answer(fx.viewPortfolio, fx.contextReady);
      let during: string | null = null, savedDuring: string | null = null;
      spyOn(window, 'print').and.callFake(() => {
        during = document.documentElement.getAttribute('data-theme');
        savedDuring = localStorage.getItem('ku-theme');
      });
      await click('#dash-print');
      expect(during as string | null).toBe('light');
      expect(savedDuring as string | null).withContext('the light theme is shown, never saved').toBe('dark');
      expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
      expect(localStorage.getItem('ku-theme')).toBe('dark');
    });
  });

  it('the drawer\'s lists take the department, type, RAG, period and workspace of the page', async () => {
    await open(`/dashboard/${D1}?ws=${WS}&dept=other&type=Operational&rag=Green&period=2026-01-01..2026-03-31`);
    await answer(fx.viewPortfolio, fx.contextOther);
    const widget = fx.viewPortfolio.widgets[1];
    body().triggerEventHandler('drill', {
      kind: 'actions', scope: 'all', title: 'Open', filter: { openOnly: true }, widget: { dashboardId: D1, widgetId: widget.id },
    });
    await render();
    const list = http.expectOne(r => r.url.endsWith(`/widgets/${widget.id}/items`));
    expect(list.request.params.get('workspaceId')).toBe(WS);
    expect(list.request.params.get('departmentId')).toBe('other');
    expect(list.request.params.get('projectType')).toBe('Operational');
    expect(list.request.params.get('rag')).toBe('Green');
    expect(list.request.params.get('period')).toBe('2026-01-01..2026-03-31');
    expect(list.request.params.has('projectId')).withContext('there projectId stays the list filter').toBeFalse();
    list.flush({ success: true, data: { items: [], totalCount: 0 } });
  });

  it('a list grouped by status asks its counts with the same values', async () => {
    await open(`/dashboard/${D1}?dept=${A1}&rag=Amber`);
    await answer(fx.viewPortfolio, fx.contextDepartment);
    const widget = fx.viewPortfolio.widgets[0];
    body().triggerEventHandler('drill', {
      kind: 'actions', scope: 'all', title: 'Open', filter: {}, groupByStatus: true, widget: { dashboardId: D1, widgetId: widget.id },
    });
    await render();
    const counts = http.expectOne(r => r.url.endsWith(`/widgets/${widget.id}/items/status-counts`));
    expect(counts.request.params.get('departmentId')).toBe(A1);
    expect(counts.request.params.get('rag')).toBe('Amber');
    counts.flush({ success: true, data: [] });
    const list = http.expectOne(r => r.url.endsWith(`/widgets/${widget.id}/items`));
    expect(list.request.params.get('departmentId')).toBe(A1);
    list.flush({ success: true, data: { items: [], totalCount: 0 } });
  });
});
