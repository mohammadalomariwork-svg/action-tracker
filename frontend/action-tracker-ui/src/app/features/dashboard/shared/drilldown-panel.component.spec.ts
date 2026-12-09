import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { DrilldownPanelComponent } from './drilldown-panel.component';
import { DrilldownRequest } from './drilldown.model';
import { DashboardWidgetService } from '../../../services/dashboard-widget.service';
import { API_ACTION_ITEMS } from '../../../shared/testing/api-fixtures';

const page = { items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0, hasNextPage: false, hasPreviousPage: false };

describe('DrilldownPanelComponent — where an action list comes from (WO-2026-11 D-2)', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  function open(request: DrilldownRequest): void {
    const f = TestBed.createComponent(DrilldownPanelComponent);
    f.componentRef.setInput('request', request);
    f.detectChanges();
  }

  it('on the dashboard pages: today\'s list routes', () => {
    open({ kind: 'actions', scope: 'all', title: 'x', filter: { overdueOnly: true } });
    http.expectOne(r => r.url.endsWith('/action-items') && r.params.get('overdueOnly') === 'true').flush({ success: true, data: page });
    open({ kind: 'actions', scope: 'mine', title: 'x', filter: { status: 4 } });
    http.expectOne(r => r.url.endsWith('/action-items/my-actions') && r.params.get('status') === '4').flush({ success: true, data: page });
  });

  it('for a stored widget: its scoped route, with the filter and "mine"', () => {
    const widget = { dashboardId: 'D1', widgetId: 'W9' };
    open({ kind: 'actions', scope: 'all', title: 'x', filter: { tagIds: ['T1'], dueBucket: 'next7' }, widget });
    const all = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/items'));
    expect(all.request.params.getAll('tagIds')).toEqual(['T1']);
    expect(all.request.params.get('dueBucket')).toBe('next7');
    expect(all.request.params.get('sortBy')).toBe('dueDate');
    expect(all.request.params.has('mine')).toBeFalse();
    all.flush({ success: true, data: page });

    open({ kind: 'actions', scope: 'mine', title: 'x', filter: { openOnly: true }, widget });
    const mine = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/items'));
    expect(mine.request.params.get('mine')).toBe('true');
    expect(mine.request.params.get('openOnly')).toBe('true');
    mine.flush({ success: true, data: page });
  });

  it("WO-2026-12 W-1: a list's own department wins over the page's; the page's other values stay", () => {
    const f = TestBed.createComponent(DrilldownPanelComponent);
    f.componentRef.setInput('context', { departmentId: 'PAGE-DEPT', period: 'thisYear' });
    f.componentRef.setInput('request', { kind: 'actions', scope: 'all', title: 'x', filter: { openOnly: true },
      widget: { dashboardId: 'D1', widgetId: 'W9' }, context: { departmentId: 'ROW-DEPT' } } as DrilldownRequest);
    f.detectChanges();
    const req = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/items'));
    expect(req.request.params.get('departmentId')).toBe('ROW-DEPT');
    expect(req.request.params.get('period')).toBe('thisYear');
    req.flush({ success: true, data: page });
  });
});

describe('DrilldownPanelComponent — badges read the JSON the API sends', () => {
  it('shows every item\'s status and priority by name (camelCase strings + codes), none as Unknown', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(DrilldownPanelComponent);
    f.componentRef.setInput('request', { kind: 'actions', scope: 'all', title: 'x', filter: {} } as DrilldownRequest);
    f.detectChanges();
    http.expectOne(r => r.url.endsWith('/action-items')).flush({ success: true, data: {
      items: API_ACTION_ITEMS, totalCount: 7, pageNumber: 1, pageSize: 20, totalPages: 1, hasNextPage: false, hasPreviousPage: false } });
    f.detectChanges();
    const read = (sel: string) => [...(f.nativeElement as HTMLElement).querySelectorAll(sel)].map(e => e.textContent!.trim());
    expect(read('app-status-badge .badge')).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue', 'Deferred', 'Cancelled']);
    expect(read('app-priority-badge .badge')).toEqual(['Low', 'Medium', 'High', 'Critical', 'Low', 'Medium', 'High']);
    http.verify();
  });

  it('only an open item is late or gets a note — never a Done, Deferred or Cancelled one', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(DrilldownPanelComponent);
    f.componentRef.setInput('request', { kind: 'actions', scope: 'all', title: 'x', filter: {} } as DrilldownRequest);
    f.detectChanges();
    // As the API sends them: isOverdue only for an open item past its planned end or flagged Overdue.
    const [, inProgress, , done, overdue, deferred, cancelled] = API_ACTION_ITEMS;
    const items = [
      { ...inProgress, daysUntilDue: -5, isOverdue: true },
      { ...done, daysUntilDue: -5, isOverdue: false },
      { ...deferred, daysUntilDue: -5, isOverdue: false },
      { ...cancelled, daysUntilDue: 1, isOverdue: false },
      { ...overdue, daysUntilDue: 3, isOverdue: true },
    ];
    http.expectOne(r => r.url.endsWith('/action-items')).flush({ success: true, data: { ...page, items, totalCount: items.length } });
    f.detectChanges();
    const sides = [...(f.nativeElement as HTMLElement).querySelectorAll('.dd-row__side')];
    expect(sides.map(s => s.querySelector('.dd-row__note')?.textContent)).toEqual(['5d overdue', undefined, undefined, undefined, 'Overdue']);
    expect(sides.map(s => s.querySelectorAll('.dd-row__meta--bad, .dd-row__note--bad').length)).withContext('in red').toEqual([2, 0, 0, 0, 2]);
    http.verify();
  });
});

describe('DashboardWidgetService (WO-2026-11 D-2)', () => {
  let http: HttpTestingController;
  let svc: DashboardWidgetService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    svc = TestBed.inject(DashboardWidgetService);
  });
  afterEach(() => http.verify());

  it('reads a whole dashboard and one widget, with the year when given', () => {
    let year = 0;
    svc.getDashboardData('D1', { year: 2025 }).subscribe(d => year = d.year);
    const req = http.expectOne(r => r.url.endsWith('/dashboards/D1/data'));
    expect(req.request.params.get('year')).toBe('2025');
    req.flush({ success: true, data: { dashboardId: 'D1', year: 2025, widgets: [] } });
    expect(year).toBe(2025);

    svc.getWidgetData({ dashboardId: 'D1', widgetId: 'W2' }).subscribe();
    const one = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W2/data'));
    expect(one.request.params.has('year')).toBeFalse();
    one.flush({ success: true, data: { widgetId: 'W2', widgetKey: 'actions.stats', settings: {}, data: null, note: null } });
  });
});
