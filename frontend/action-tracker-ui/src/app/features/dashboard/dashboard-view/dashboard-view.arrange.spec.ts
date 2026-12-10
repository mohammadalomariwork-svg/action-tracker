import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of } from 'rxjs';

import { errorInterceptor } from '../../../core/interceptors/error.interceptor';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { DashboardData, DashboardView } from '../../../models/dashboard-widget.model';
import { Db3Fixtures, db3 } from '../../../shared/testing/db3-fixtures';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { WIDGET_DATA } from '../widgets/testing/widget-test-data';
import { DashboardBodyComponent } from './dashboard-body.component';
import { DashboardViewComponent } from './dashboard-view.component';
import { DASHBOARD_WORKSPACE_MEMORY_KEY } from './dashboard-workspace-memory';
import { WidgetHostComponent } from './widget-host.component';
import { dashboardMatcher } from './dashboard.matcher';

@Component({ standalone: true, template: 'elsewhere' })
class ElsewhereComponent {}

/**
 * WO-2026-15 DB-3 — each user's own widget order on the dashboard page: Arrange draws every widget with a handle and
 * Move earlier / Move later (everything a drag does, the keyboard does), the rows re-flow as they will be drawn, Done
 * saves once, Cancel puts the order back, Reset removes the user's own order; a refusal is said in place; the data are
 * not loaded again. Responses: `api-fixtures-db3.json`, generated from the DTOs.
 */
describe('DashboardViewComponent — arranging (WO-2026-15 DB-3)', () => {
  let fx: Db3Fixtures;
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  let canView: boolean;
  let toasts: string[];

  beforeEach(() => {
    fx = db3();
    canView = true;
    toasts = [];
    sessionStorage.removeItem(DASHBOARD_WORKSPACE_MEMORY_KEY);
    TestBed.configureTestingModule({ providers: [
      provideRouter([{ matcher: dashboardMatcher, component: DashboardViewComponent }, { path: '**', component: ElsewhereComponent }]),
      provideHttpClient(withInterceptors([errorInterceptor])), provideHttpClientTesting(),
      { provide: AuthService, useValue: { currentUser$: of({ userId: 'u1', displayName: 'Sara Khalil', roles: [] }) } },
      { provide: ToastService, useValue: { error: (m: string) => toasts.push(m), success: (m: string) => toasts.push('ok: ' + m), info: () => {} } },
      { provide: PermissionStateService, useValue: { permissions$: of([]), hasPermission: (area: string, action: string) => area === 'Dashboard' && action === 'View' ? canView : true } },
    ] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  const el = () => harness.routeNativeElement as HTMLElement;
  const text = (sel: string) => [...el().querySelectorAll(sel)].map(e => e.textContent!.replace(/\s+/g, ' ').trim());
  const render = async () => { harness.detectChanges(); await harness.fixture.whenStable(); harness.detectChanges(); };
  const one = (url: string): TestRequest => http.expectOne(r => r.urlWithParams.endsWith(url));
  const withFigures = (d: DashboardData): DashboardData =>
    ({ ...d, widgets: d.widgets.map(w => ({ ...w, data: WIDGET_DATA[w.widgetKey], failed: false })) });
  /** The widgets as drawn, by id, in order (arranging or not). */
  const drawn = () => harness.fixture.debugElement.queryAll(By.directive(WidgetHostComponent))
    .map(h => (h.componentInstance as WidgetHostComponent).widget().id);
  const ids = (v: DashboardView) => v.widgets.map(w => w.id);
  const button = (label: string) => el().querySelector<HTMLButtonElement>(`button[aria-label="${label}"]`)!;
  const click = async (b: HTMLElement) => { b.click(); await render(); };
  const live = () => text('.dash-arrange [aria-live]')[0] ?? '';

  async function open(mine: DashboardView[], data: DashboardData = fx.dataStandard): Promise<void> {
    harness = await RouterTestingHarness.create(`/dashboard/${mine[0].id}`);
    one('/dashboards/mine').flush({ success: true, data: mine });
    await render();
    one(`/dashboards/${mine[0].id}/data`).flush({ success: true, data: withFigures(data) });
    await render();
  }

  it('offers Arrange to a holder of Dashboard.View on a dashboard of two or more widgets, beside Print', async () => {
    await open([fx.viewStandard]);
    expect(el().querySelector('#dash-arrange')?.textContent).toContain('Arrange');
    expect(el().querySelector('#dash-print')).not.toBeNull();
    expect(el().querySelector('.dash-arrange, .arr-cell')).toBeNull();
    expect(drawn()).toEqual(ids(fx.viewStandard));
  });

  it('offers no Arrange for one widget', async () => {
    await open([{ ...fx.viewStandard, widgets: fx.viewStandard.widgets.slice(0, 1) }],
      { ...fx.dataStandard, widgets: fx.dataStandard.widgets.slice(0, 1) });
    expect(el().querySelector('#dash-arrange')).toBeNull();
    expect(el().querySelector('#dash-print')).not.toBeNull();
  });

  it('offers no Arrange without Dashboard.View', async () => {
    canView = false;
    await open([fx.viewStandard]);
    expect(el().querySelector('#dash-arrange')).toBeNull();
  });

  it('draws every widget with a handle and Move buttons, its content inert and short; the focus goes to the bar', async () => {
    await open([fx.viewStandard]);
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);

    expect(el().querySelector('#dash-arrange')).toBeNull();
    expect(el().querySelector('#dash-print')).withContext('no print while arranging').toBeNull();
    expect(el().querySelectorAll('.arr-cell').length).toBe(5);
    expect(el().querySelectorAll('.arr-cell [cdkDragHandle], .arr-cell .arr-cell__grip').length).toBe(5);
    const bodies = [...el().querySelectorAll<HTMLElement>('.arr-cell__body')];
    expect(bodies.every(b => b.hasAttribute('inert'))).withContext('no drill-down, nothing to focus inside').toBeTrue();
    expect(getComputedStyle(bodies[0]).pointerEvents).toBe('none');
    expect(text('.arr-cell__title')).toEqual(fx.viewStandard.widgets.map(w => w.title));
    expect(document.activeElement?.id).toBe('dash-arrange-title');
    expect(el().querySelector('#dash-arrange-reset')).withContext('nothing of their own to reset').toBeNull();
    expect(button('Move Action items at a glance earlier').disabled).toBeTrue();
    expect(button('Move Open items by age later').disabled).toBeTrue();
  });

  it('Move later / earlier re-flow the rows as they will be drawn, say so, and keep the focus on the button', async () => {
    await open([fx.viewStandard]);
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    const rowClasses = () => [...el().querySelectorAll('.arr-row')].map(r => r.className.includes('arr-full') ? 'full' : r.className.match(/dash-grid--(\S+)/)![1]);
    expect(rowClasses()).toEqual(['full', '1-2', '2-1']);

    const later = button('Move Action items at a glance later');
    later.focus();
    await click(later);
    expect(text('.arr-cell__title')[1]).toBe('Action items at a glance');
    expect(rowClasses()).withContext('status alone, stats alone, priority + due, age').toEqual(['full', 'full', '2', 'full']);
    expect(live()).toBe('Moved Action items at a glance to position 2 of 5.');
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(button('Move Action items at a glance later'));

    await click(button('Move Action items at a glance earlier'));
    expect(drawn()).toEqual(ids(fx.viewStandard));
    expect(live()).toBe('Moved Action items at a glance to position 1 of 5.');
  });

  it('a drop puts the widget where the pointer is, the rest in their order — places the Move buttons also reach', async () => {
    await open([fx.viewStandard]);
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    const body = harness.fixture.debugElement.query(By.directive(DashboardBodyComponent)).componentInstance as DashboardBodyComponent;
    const [stats, status, priority, due, age] = ids(fx.viewStandard);

    // Age (row 3) dropped first in row 1.
    body.dropTo(age, { row: 0, index: 0 });
    await render();
    expect(drawn()).toEqual([age, stats, status, priority, due]);
    expect(live()).toBe('Moved Open items by age to position 1 of 5.');

    // The same place again: nothing changes, nothing is said.
    body.dropTo(age, { row: 0, index: 0 });
    await render();
    expect(drawn()).toEqual([age, stats, status, priority, due]);

    // A drop as CDK reports it: the place comes from the drop point on the screen — the top half of the first widget.
    const first = el().querySelector<HTMLElement>(`.arr-cell[data-arr-id="${age}"]`)!.getBoundingClientRect();
    body.dropped({ item: { data: due }, dropPoint: { x: first.left + 20, y: first.top + 10 } } as never);
    await render();
    expect(drawn()).toEqual([due, age, stats, status, priority]);
    expect(live()).toBe('Moved Open items by due date to position 1 of 5.');

    // Its own place does not count: dropped on the first half of its neighbour in the same row, it stays where it was.
    const next = el().querySelector<HTMLElement>(`.arr-cell[data-arr-id="${age}"]`)!.getBoundingClientRect();
    body.dropped({ item: { data: due }, dropPoint: { x: next.left + 10, y: next.top + next.height / 2 } } as never);
    await render();
    expect(drawn()).toEqual([due, age, stats, status, priority]);

    // Dropped on the second half of the last widget: it goes last.
    const last = el().querySelector<HTMLElement>(`.arr-cell[data-arr-id="${priority}"]`)!.getBoundingClientRect();
    body.dropped({ item: { data: stats }, dropPoint: { x: last.right - 10, y: last.top + last.height / 2 } } as never);
    await render();
    expect(drawn()).toEqual([due, age, status, priority, stats]);
    expect(live()).toBe('Moved Action items at a glance to position 5 of 5.');
  });

  it('Done saves the order once and draws the answer, loading no data again', async () => {
    await open([fx.viewStandard]);
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    // To the fixture's own order: Age, Due, Stats, Status, Priority.
    const body = harness.fixture.debugElement.query(By.directive(DashboardBodyComponent)).componentInstance as DashboardBodyComponent;
    body.moved.emit({ order: fx.layoutBody.widgetIds, movedId: fx.layoutBody.widgetIds[0] });
    await render();
    await click(el().querySelector<HTMLElement>('#dash-arrange-done')!);

    const put = one(`/dashboards/${fx.viewStandard.id}/my-layout`);
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual(fx.layoutBody);
    put.flush({ success: true, data: fx.viewOwn });
    await render();

    expect(el().querySelector('.dash-arrange, .arr-cell')).toBeNull();
    expect(drawn()).toEqual(ids(fx.viewOwn));
    expect(toasts).toEqual(['ok: Your order of this dashboard is saved.']);
    expect(document.activeElement?.id).toBe('dash-arrange');
  });

  it('Done with the order as it was, and Cancel, send nothing', async () => {
    await open([fx.viewStandard]);
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    await click(el().querySelector<HTMLElement>('#dash-arrange-done')!);
    expect(el().querySelector('.dash-arrange')).toBeNull();

    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    await click(button('Move Action items at a glance later'));
    await click(el().querySelector<HTMLElement>('#dash-arrange-cancel')!);
    expect(el().querySelector('.dash-arrange')).toBeNull();
    expect(drawn()).withContext('the order as it was').toEqual(ids(fx.viewStandard));
    expect(document.activeElement?.id).toBe('dash-arrange');
  });

  it('Reset to the standard order is offered for an own order only, and removes it', async () => {
    await open([fx.viewOwn], fx.dataOwn);
    expect(drawn()).toEqual(ids(fx.viewOwn));
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    await click(el().querySelector<HTMLElement>('#dash-arrange-reset')!);

    const del = one(`/dashboards/${fx.viewOwn.id}/my-layout`);
    expect(del.request.method).toBe('DELETE');
    del.flush({ success: true, data: fx.viewStandard });
    await render();
    expect(drawn()).toEqual(ids(fx.viewStandard));
    expect(el().querySelector('.dash-arrange')).toBeNull();
    expect(toasts).toEqual(['ok: This dashboard is back in its standard order.']);
  });

  it('a refused save is said in the bar, not in a toast, and arranging goes on', async () => {
    await open([fx.viewStandard]);
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    await click(button('Move Action items at a glance later'));
    await click(el().querySelector<HTMLElement>('#dash-arrange-done')!);
    one(`/dashboards/${fx.viewStandard.id}/my-layout`)
      .flush({ success: false, message: 'The service is busy. Try again in a minute.' }, { status: 503, statusText: 'x' });
    await render();
    await new Promise(r => setTimeout(r));

    expect(text('#dash-arrange-error')).toEqual(['The service is busy. Try again in a minute.']);
    expect(toasts).toEqual([]);
    expect(el().querySelectorAll('.arr-cell').length).toBe(5);
    expect(text('.arr-cell__title')[1]).toBe('Action items at a glance');
  });

  it('another dashboard ends arranging and saves nothing', async () => {
    const other: DashboardView = { ...fx.viewStandard, id: 'db300000-0000-4000-8000-0000000000d2', name: 'Other', systemKey: null, isSystem: false };
    await open([fx.viewStandard, other]);
    await click(el().querySelector<HTMLElement>('#dash-arrange')!);
    await click(button('Move Action items at a glance later'));

    (el().querySelectorAll('app-dash-tabs a')[1] as HTMLElement).click();
    await render();
    one(`/dashboards/${other.id}/data`).flush({ success: true, data: withFigures({ ...fx.dataStandard, dashboardId: other.id }) });
    await render();
    expect(el().querySelector('.dash-arrange, .arr-cell')).toBeNull();
  });
});

describe('DashboardBodyComponent outside the dashboard page (WO-2026-15 DB-3)', () => {
  it('draws no arrange controls unless the page asks for them (the builder preview never does)', () => {
    const fx = db3();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const fixture = TestBed.createComponent(DashboardBodyComponent);
    fixture.componentRef.setInput('widgets', fx.viewStandard.widgets);
    fixture.componentRef.setInput('dashboardId', fx.viewStandard.id);
    fixture.componentRef.setInput('states', new Map());
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelectorAll('app-widget-host').length).toBe(5);
    expect(host.querySelector('.arr, .arr-cell, [cdkDropList], .arr-cell__grip')).toBeNull();
  });
});
