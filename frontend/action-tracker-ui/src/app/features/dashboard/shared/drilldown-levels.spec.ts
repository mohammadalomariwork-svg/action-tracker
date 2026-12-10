import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';

import { DrilldownPanelComponent } from './drilldown-panel.component';
import { DrilldownRequest, DrillRow } from './drilldown.model';
import { kpiMeasuresNext, projectMilestonesNext } from '../widgets/drill-levels';
import D5 from '../widgets/testing/api-fixtures-d5.json';

// WO-2026-11 D-5: the drawer's levels — breadcrumb, Back, Esc, focus, and each level listing exactly
// the number its row showed. Responses are generated from the DTOs (api-fixtures-d5.json).

const widget = { dashboardId: 'D1', widgetId: 'W9' };
const ok = (data: unknown) => ({ success: true, data });

describe('DrilldownPanelComponent — levels (WO-2026-11 D-5)', () => {
  let http: HttpTestingController;
  let f: ComponentFixture<DrilldownPanelComponent>;
  let el: HTMLElement;
  let closed: number;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => { http.verify(); f?.destroy(); document.querySelectorAll('.spec-opener').forEach(e => e.remove()); });

  async function open(request: DrilldownRequest, inputs: { workspaceId?: string; year?: number } = {}): Promise<void> {
    f = TestBed.createComponent(DrilldownPanelComponent);
    el = f.nativeElement;
    document.body.appendChild(el);
    closed = 0;
    f.componentInstance.closed.subscribe(() => closed++);
    if (inputs.workspaceId) f.componentRef.setInput('workspaceId', inputs.workspaceId);
    if (inputs.year) f.componentRef.setInput('year', inputs.year);
    f.componentRef.setInput('request', request);
    f.detectChanges();
    await f.whenStable();
  }
  async function settle(): Promise<void> { f.detectChanges(); await f.whenStable(); f.detectChanges(); }
  const text = (sel: string) => [...el.querySelectorAll(sel)].map(e => e.textContent!.replace(/\s+/g, ' ').trim());
  const count = () => el.querySelector('.dd__count')!.textContent!.trim();
  const crumbs = () => text('.dd-crumbs__path li');
  const key = (k: string) => document.dispatchEvent(new KeyboardEvent('keydown', { key: k }));
  const items = () => http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/items'));

  it('the first level is as before: no breadcrumb, no Back; its heading takes focus; Esc closes and focus goes back', async () => {
    const opener = document.createElement('button');
    opener.className = 'spec-opener';
    document.body.appendChild(opener);
    opener.focus();
    await open({ kind: 'rows', title: 'Projects', rows: [{ title: 'A', link: ['/projects', 'P1'] }] });
    expect(el.querySelector('.dd-crumbs')).toBeNull();
    expect(document.activeElement).toBe(el.querySelector('.dd__title'));
    expect(el.querySelector('.dd-row')!.tagName).toBe('A');
    key('Escape');
    expect(closed).toBe(1);
    f.componentRef.setInput('request', null);
    await settle();
    expect(document.activeElement).toBe(opener);
  });

  it('a grouped list asks for its rows by status and for each group\'s count, with the same filter and measure', async () => {
    await open({ kind: 'actions', scope: 'all', title: 'Hessa', filter: { assigneeId: 'u-17' }, groupByStatus: true, measure: 'completed', widget });
    const list = items();
    const groups = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/items/status-counts'));
    for (const r of [list, groups]) {
      expect(r.request.params.get('assigneeId')).toBe('u-17');
      expect(r.request.params.get('measure')).toBe('completed');
    }
    expect(list.request.params.get('sortBy')).toBe('statusDue');
    list.flush(ok(D5.actionPage));
    groups.flush(ok(D5.statusCounts));
    await settle();
    expect(text('.dd-group')).toEqual(['To Do 2', 'In Progress 1', 'Done 1']);
    expect(count()).toBe('4');
    // Each header stands right before the first item of its status
    const order = [...el.querySelectorAll('.dd__body > .dd-group, .dd__body > .dd-row, .dd__body > .dd-item')].map(e => e.className.split(' ')[0]);
    expect(order).toEqual(['dd-group', 'dd-item', 'dd-row', 'dd-group', 'dd-row', 'dd-group', 'dd-row']);
  });

  it('an ungrouped list keeps the planned-end sort and asks for no counts', async () => {
    await open({ kind: 'actions', scope: 'all', title: 'x', filter: { openOnly: true }, widget });
    const list = items();
    expect(list.request.params.get('sortBy')).toBe('dueDate');
    expect(list.request.params.has('measure')).toBeFalse();
    list.flush(ok(D5.actionPage));
    await settle();
    expect(el.querySelector('.dd-group')).toBeNull();
  });

  it('an item with sub-items opens them; Back and Esc go up a level without asking again, focus back on the button', async () => {
    await open({ kind: 'actions', scope: 'all', title: 'Open items', filter: {}, widget });
    items().flush(ok(D5.actionPage));
    await settle();
    const next = el.querySelector<HTMLButtonElement>('.dd-next')!;
    expect(next.textContent!.trim()).toBe('2 sub-items');
    expect(el.querySelectorAll('.dd-next').length).toBe(1);   // the only item with sub-items

    next.focus();   // as a real click leaves it
    next.click();
    await settle();
    http.expectOne(r => r.url.endsWith(`/action-items/${D5.actionPage.items[0].id}/sub-items`)).flush(ok(D5.subItems));
    await settle();
    expect(crumbs()).toEqual(['Open items', 'Item 1']);
    expect(el.querySelector('[aria-current]')!.textContent!.trim()).toBe('Item 1');
    expect(count()).toBe('2');
    expect(text('.dd-row__title')).toEqual(['Draft the plan', 'Review with the unit']);
    expect(document.activeElement).toBe(el.querySelector('.dd__title'));
    expect(el.querySelector('.dd-row')!.getAttribute('href')).toBe(`/actions/${D5.actionPage.items[0].id}/view`);

    el.querySelector<HTMLButtonElement>('.dd-crumbs__back')!.click();
    await settle();
    expect(el.querySelector('.dd-crumbs')).toBeNull();
    expect(count()).toBe('4');
    expect(document.activeElement).toBe(el.querySelector('.dd-next'));

    el.querySelector<HTMLButtonElement>('.dd-next')!.click();
    await settle();
    http.expectOne(r => r.url.endsWith('/sub-items')).flush(ok(D5.subItems));
    await settle();
    key('Escape');
    await settle();
    expect(closed).toBe(0);
    expect(el.querySelector('.dd-crumbs')).toBeNull();
    key('Escape');
    expect(closed).toBe(1);
  });

  it('project → milestones → items: each level lists its row\'s number, in the chosen workspace', async () => {
    const project: DrillRow = { title: 'Campus network refresh', link: ['/projects', 'P1'], next: projectMilestonesNext('P1', 'Campus network refresh', 2) };
    await open({ kind: 'rows', title: 'Projects', rows: [project], widget }, { workspaceId: 'WS-A' });
    const next = el.querySelector<HTMLButtonElement>('.dd-next')!;
    expect(next.textContent!.trim()).toBe('2 milestones');
    next.focus();
    next.click();
    await settle();
    const ms = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/projects/P1/milestones'));
    expect(ms.request.params.get('workspaceId')).toBe('WS-A');
    ms.flush(ok(D5.milestones));
    await settle();
    expect(count()).toBe('2');
    expect(document.activeElement).withContext("focus moves to the new level's heading").toBe(el.querySelector('.dd__title'));
    expect(text('.dd-row__title')).toEqual(['Design', 'General']);
    expect(text('.dd-next')).toEqual(['4 action items']);   // the General milestone has none to list

    el.querySelector<HTMLButtonElement>('.dd-next')!.click();
    await settle();
    const list = items();
    expect(list.request.params.get('projectId')).toBe(D5.milestones.projectId);
    expect(list.request.params.get('milestoneId')).toBe(D5.milestones.milestones[0].id);
    expect(list.request.params.get('workspaceId')).toBe('WS-A');
    list.flush(ok(D5.actionPage));
    await settle();
    expect(count()).toBe('4');
    expect(crumbs()).toEqual(['Projects', 'Campus network refresh', 'Design']);

    el.querySelectorAll<HTMLButtonElement>('.dd-crumbs__link')[0].click();
    await settle();
    expect(el.querySelector('.dd-crumbs')).toBeNull();
    expect(text('.dd-next')).toEqual(['2 milestones']);
  });

  it('a KPI opens its targets and actuals of the dashboard\'s year; a list the user may not open says why', async () => {
    const kpi: DrillRow = { title: 'Service availability', link: ['/strategy', 'objectives', 'O1'], next: kpiMeasuresNext('K1', 'Service availability', 2, 1) };
    await open({ kind: 'rows', title: 'KPIs', rows: [kpi], widget }, { year: 2025 });
    expect(text('.dd-next')).toEqual(['2 targets · 1 actual']);
    el.querySelector<HTMLButtonElement>('.dd-next')!.click();
    await settle();
    const req: TestRequest = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/kpis/K1/measures'));
    expect(req.request.params.get('year')).toBe('2025');
    expect(req.request.params.has('workspaceId')).withContext('no workspace chosen').toBeFalse();
    req.flush(ok(D5.kpiMeasures));
    await settle();
    expect(text('.dd-group')).toEqual(['Targets 2', 'Actuals 1']);
    expect(count()).toBe('3');
    const links = [...el.querySelectorAll('a.dd-row')].map(a => a.getAttribute('href'));
    expect(links).toEqual([`/admin/kpis/${D5.kpiMeasures.kpiId}/targets`, `/admin/kpis/${D5.kpiMeasures.kpiId}/targets`,
      `/admin/kpis/${D5.kpiMeasures.kpiId}/targets/${D5.kpiMeasures.actuals[0].kpiTargetId}/actuals`]);

    el.querySelector<HTMLButtonElement>('.dd-crumbs__back')!.click();
    await settle();
    el.querySelector<HTMLButtonElement>('.dd-next')!.click();
    await settle();
    http.expectOne(r => r.url.endsWith('/kpis/K1/measures')).flush(ok(D5.kpiMeasuresNoTargets));
    await settle();
    expect(text('.dd-note')).toEqual([D5.kpiMeasuresNoTargets.targetsNote!]);
    expect(count()).toBe('1');
  });

  it('WO-2026-15 DB-2: the KPI level goes with the chosen workspace, as the KPI row was counted', async () => {
    const kpi: DrillRow = { title: 'Service availability', link: ['/strategy', 'objectives', 'O1'], next: kpiMeasuresNext('K1', 'Service availability', 2, 1) };
    await open({ kind: 'rows', title: 'KPIs', rows: [kpi], widget }, { year: 2025, workspaceId: 'WS-A' });
    el.querySelector<HTMLButtonElement>('.dd-next')!.click();
    await settle();
    const req: TestRequest = http.expectOne(r => r.url.endsWith('/dashboards/D1/widgets/W9/kpis/K1/measures'));
    expect(req.request.params.get('workspaceId')).toBe('WS-A');
    expect(req.request.params.get('year')).toBe('2025');
    req.flush(ok(D5.kpiMeasures));
    await settle();
    expect(count()).toBe('3');
  });

  it('without a stored widget the levels that need one are not offered — the row stays a link', async () => {
    const project: DrillRow = { title: 'P', link: ['/projects', 'P1'], next: projectMilestonesNext('P1', 'P', 2) };
    await open({ kind: 'rows', title: 'Projects', rows: [project] });
    expect(el.querySelector('.dd-next')).toBeNull();
    expect(el.querySelector('.dd-row')!.tagName).toBe('A');
  });

  it('a row with no page of its own leads down by itself; one with nothing to list is plain', async () => {
    const down = { kind: 'actions', scope: 'all', title: 'On time', filter: { assigneeId: 'u-17' }, measure: 'onTime', groupByStatus: true } as const;
    await open({ kind: 'rows', title: 'Hessa', widget, rows: [
      { title: 'Completed on time', meta: '3', link: null, next: { label: '3 action items', request: down } },
      { title: 'Completed late', meta: '0', link: null },
    ] });
    expect(el.querySelector('.dd-row--btn')!.tagName).toBe('BUTTON');
    expect(el.querySelector('.dd-row--static')!.tagName).toBe('DIV');
    el.querySelector<HTMLButtonElement>('.dd-row--btn')!.click();
    await settle();
    const list = items();
    expect(list.request.params.get('measure')).toBe('onTime');
    list.flush(ok({ ...D5.actionPage, items: D5.actionPage.items.slice(0, 3), totalCount: 3 }));
    http.expectOne(r => r.url.endsWith('/items/status-counts')).flush(ok(D5.statusCounts.slice(0, 2)));
    await settle();
    expect(count()).toBe('3');
  });

  it('the header link leads to the level\'s own record (an objective), outside the counted rows', async () => {
    await open({ kind: 'rows', title: 'SO-001', subtitle: 'Grow', headerLink: { label: 'Open this objective', link: ['/strategy', 'objectives', 'O1'] },
      rows: [{ title: 'KPI 1', link: ['/strategy', 'objectives', 'O1'] }, { title: 'KPI 2', link: ['/strategy', 'objectives', 'O1'] }] });
    const link = el.querySelector<HTMLAnchorElement>('.dd__link')!;
    expect(link.textContent!.trim()).toBe('Open this objective');
    expect(link.getAttribute('href')).toBe('/strategy/objectives/O1');
    expect(count()).toBe('2');
    expect(text('.dd-row__title')).toEqual(['KPI 1', 'KPI 2']);
  });

  it('"Try again" after a failed "Show more" asks for the page that failed, not the first page again', async () => {
    await open({ kind: 'actions', scope: 'all', title: 'x', filter: {}, widget });
    items().flush(ok({ ...D5.actionPage, totalCount: 30 }));
    await settle();
    el.querySelector<HTMLButtonElement>('.dd__more')!.click();
    await settle();
    items().flush({ success: false }, { status: 500, statusText: 'Error' });
    await settle();
    el.querySelector<HTMLButtonElement>('.dd-state--bad button')!.click();
    await settle();
    const again = items();
    expect(again.request.params.get('pageNumber')).toBe('2');
    again.flush(ok({ ...D5.actionPage, items: D5.actionPage.items.map((x, i) => ({ ...x, id: `page2-${i}` })), pageNumber: 2, totalCount: 30 }));
    await settle();
    expect(el.querySelectorAll('.dd__body .dd-row').length).toBe(8);
  });
});
