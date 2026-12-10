import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of } from 'rxjs';

import { errorInterceptor } from '../../../core/interceptors/error.interceptor';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { DashboardData, WidgetState } from '../../../models/dashboard-widget.model';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { W7Fixtures, w7 } from '../../../shared/testing/w7-fixtures';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { projectKey } from '../widgets/roadmap/roadmap-scenario.store';
import { dashboardLeaveGuard } from './dashboard-leave.guard';
import { DashboardViewComponent } from './dashboard-view.component';
import { DASHBOARD_WORKSPACE_MEMORY_KEY } from './dashboard-workspace-memory';
import { dashboardMatcher } from './dashboard.matcher';

@Component({ standalone: true, template: 'elsewhere' })
class ElsewhereComponent {}

/**
 * WO-2026-12 W-7 — the dashboard page and the roadmap's scenario: while it is on, the roadmap widgets show its answer and
 * every other widget its live figures; a new view of the page (the workspace) works the moves out again; the same dashboard
 * at another address keeps them; another dashboard or page with moves asks first; the browser warns on reload or close;
 * Arrange keeps it; nothing but the scenario's POST is sent for it. Answers: `api-fixtures-w7.json`.
 */
describe('DashboardViewComponent — roadmap scenario (W-7)', () => {
  let fx: W7Fixtures;
  let http: HttpTestingController;
  let harness: RouterTestingHarness;

  beforeEach(() => {
    fx = w7();
    sessionStorage.removeItem(DASHBOARD_WORKSPACE_MEMORY_KEY);
    TestBed.configureTestingModule({ providers: [
      provideRouter([
        { matcher: dashboardMatcher, component: DashboardViewComponent, canDeactivate: [dashboardLeaveGuard] },
        { path: '**', component: ElsewhereComponent },
      ]),
      provideHttpClient(withInterceptors([errorInterceptor])), provideHttpClientTesting(),
      { provide: AuthService, useValue: { currentUser$: of({ userId: 'u1', displayName: 'Sara Khalil', roles: [] }) } },
      { provide: ToastService, useValue: { error: () => {}, success: () => {}, info: () => {} } },
      { provide: PermissionStateService, useValue: { permissions$: of([]), hasPermission: () => true } },
    ] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  const el = () => harness.routeNativeElement as HTMLElement;
  const page = () => harness.routeDebugElement!.componentInstance as DashboardViewComponent;
  const render = async () => { harness.detectChanges(); await harness.fixture.whenStable(); harness.detectChanges(); };
  const one = (url: string): TestRequest => http.expectOne(r => r.urlWithParams.includes(url));
  const scenarioReq = (): TestRequest => http.expectOne(r => r.method === 'POST' && r.url.endsWith(`/widgets/${fx.ids.gantt}/scenario`));
  const state = (id: string): WidgetState<unknown> => page().states().get(id)!;
  const liveOf = (id: string) => fx.live.widgets.find(w => w.widgetId === id)!.data;
  const answerOf = (id: string) => fx.moved.widgets.find(w => w.widgetId === id)!.data;
  const dialog = () => harness.fixture.debugElement.query(By.directive(ConfirmDialogComponent)).componentInstance as ConfirmDialogComponent;

  async function open(data: DashboardData = fx.live): Promise<void> {
    harness = await RouterTestingHarness.create(`/dashboard/${fx.ids.dashboard}`);
    one('/dashboards/mine').flush({ success: true, data: [fx.dashboard] });
    await render();
    one(`/dashboards/${fx.ids.dashboard}/data`).flush({ success: true, data });
    await render();
    spyOn(dialog(), 'open');   // the question's texts and answer are the page's; Bootstrap's modal is the dialog's own spec
  }

  /** A few turns of the event loop without `whenStable`: a navigation held by the question is a pending task until answered. */
  async function turns(): Promise<void> {
    for (let i = 0; i < 3; i++) { await new Promise(r => setTimeout(r)); harness.detectChanges(); }
  }

  async function scenarioWithMove(): Promise<void> {
    await open();
    el().querySelector<HTMLButtonElement>('#rm-scenario-switch')!.click();
    scenarioReq().flush({ success: true, data: fx.start });
    await render();
    page().scenario.move(projectKey(fx.ids.p1), fx.moves.p1End);
    scenarioReq().flush({ success: true, data: fx.moved });
    await render();
  }

  it('the roadmap widgets show the scenario\'s answer, every other widget its live figures', async () => {
    await scenarioWithMove();
    for (const id of [fx.ids.gantt, fx.ids.load, fx.ids.watch]) expect(state(id).data).toEqual(answerOf(id));
    expect(state(fx.ids.stats).data).toEqual(liveOf(fx.ids.stats));
    expect(el().querySelectorAll('.rm-scn').length).toBe(3);
  });

  it('with the mode off the page shows the live figures exactly', async () => {
    await open();
    for (const w of fx.live.widgets) expect(state(w.widgetId)).toEqual({ data: w.data ?? null, loading: false, failed: false });
    expect(el().querySelectorAll('.rm-scn, .rm__handle').length).toBe(0);
  });

  it('another workspace keeps the moves and works them out on it; the roadmap widgets wait for that answer', async () => {
    await scenarioWithMove();
    const ws = fx.live.workspaces[0].id;
    page().setWorkspace(ws);
    await render();
    one(`/dashboards/${fx.ids.dashboard}/data`).flush({ success: true, data: fx.live });
    await render();
    expect(state(fx.ids.gantt).loading).withContext('the scenario on the new view is on its way').toBeTrue();
    expect(state(fx.ids.stats).loading).toBeFalse();
    const req = scenarioReq();
    expect(req.request.params.get('workspaceId')).toBe(ws);
    expect(req.request.body.moves).toEqual([{ projectId: fx.ids.p1, newDate: fx.moves.p1End }]);
    req.flush({ success: true, data: fx.moved });
    await render();
    expect(state(fx.ids.gantt).data).toEqual(answerOf(fx.ids.gantt));
  });

  it('the same dashboard at another address goes on; another dashboard or page with moves asks first', async () => {
    await scenarioWithMove();
    expect(page().canLeave(`/dashboard/${fx.ids.dashboard.toUpperCase()}?ws=x`)).toBeTrue();
    expect(page().canLeave('/dashboard')).withContext('its first tab').toBeTrue();

    const stay = page().canLeave('/projects') as Promise<boolean>;
    await render();
    expect(dialog().open).toHaveBeenCalledTimes(1);
    expect(dialog().title()).toBe('Leave the scenario?');
    expect(dialog().message()).toBe('Your 1 move on the roadmap is not saved anywhere. Leaving this dashboard drops it; the live plans stay as they are.');
    dialog().confirmed.emit(false);
    expect(await stay).toBeFalse();
    expect(page().scenario.moveCount()).toBe(1);
  });

  it('leaving through the router with moves asks; "Leave" drops the scenario and goes', async () => {
    await scenarioWithMove();
    const router = TestBed.inject(Router);
    const going = router.navigateByUrl('/elsewhere');
    await turns();
    expect(dialog().open).toHaveBeenCalledTimes(1);
    expect(dialog().confirmLabel()).toBe('Leave');
    const scenario = page().scenario;
    dialog().confirmed.emit(true);
    expect(await going).toBeTrue();
    expect(scenario.active()).toBeFalse();
    expect(harness.routeNativeElement?.textContent).toContain('elsewhere');
  });

  it('closed without an answer (Escape) the question is a "no": the page stays and the moves are kept', async () => {
    await scenarioWithMove();
    const router = TestBed.inject(Router);
    const going = router.navigateByUrl('/elsewhere');
    await turns();
    expect(dialog().open).toHaveBeenCalledTimes(1);
    dialog().modalEl.nativeElement.dispatchEvent(new Event('hidden.bs.modal'));
    expect(await going).toBeFalse();
    expect(page().scenario.moveCount()).toBe(1);
    expect(page().scenario.active()).toBeTrue();
  });

  it('without moves nothing is asked', async () => {
    await open();
    el().querySelector<HTMLButtonElement>('#rm-scenario-switch')!.click();
    scenarioReq().flush({ success: true, data: fx.start });
    await render();
    expect(page().canLeave('/projects')).toBeTrue();
  });

  /** Karma reports any `beforeunload` it sees through `window.onbeforeunload` as a reload; it is set aside while this one goes. */
  function sendBeforeUnload(): Event {
    const event = new Event('beforeunload', { cancelable: true });
    const karmas = window.onbeforeunload;
    window.onbeforeunload = null;
    try { window.dispatchEvent(event); } finally { window.onbeforeunload = karmas; }
    return event;
  }

  it('the browser warns on reload or close while there are moves, not otherwise', async () => {
    await open();
    expect(sendBeforeUnload().defaultPrevented).toBeFalse();

    el().querySelector<HTMLButtonElement>('#rm-scenario-switch')!.click();
    scenarioReq().flush({ success: true, data: fx.start });
    await render();
    page().scenario.move(projectKey(fx.ids.p1), fx.moves.p1End);
    scenarioReq().flush({ success: true, data: fx.moved });
    expect(sendBeforeUnload().defaultPrevented).toBeTrue();
  });

  it('Arrange keeps the scenario: its banner stays, the handles are inert with the rest', async () => {
    await scenarioWithMove();
    el().querySelector<HTMLButtonElement>('#dash-arrange')!.click();
    await render();
    expect(page().scenario.active()).toBeTrue();
    expect(el().querySelectorAll('.rm-scn').length).toBe(3);
    const handle = el().querySelector<HTMLElement>('.rm__handle')!;
    expect(handle.closest('[inert]')).withContext('inside the inert widget body').not.toBeNull();
    el().querySelector<HTMLButtonElement>('#dash-arrange-cancel')!.click();
    await render();
    expect(page().scenario.moveCount()).toBe(1);
  });
});
