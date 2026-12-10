import { Component, computed, inject, signal } from '@angular/core';
import { ComponentFixture, TestBed, fakeAsync, flush, tick } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';

import { DashboardData, WidgetRef, WidgetState } from '../../../../models/dashboard-widget.model';
import { RoadmapGanttData, RoadmapScenarioAnswer } from '../../../../models/roadmap-widget.model';
import { W7Fixtures, w7 } from '../../../../shared/testing/w7-fixtures';
import { RoadmapGanttWidgetComponent } from './roadmap-gantt-widget.component';
import { RoadmapLoadByMonthWidgetComponent } from './roadmap-load-by-month-widget.component';
import { roadmapScale } from './roadmap-parts';
import { KEY_PAUSE_MS, RoadmapScenarioStore, ScenarioAsk, milestoneKey, projectKey } from './roadmap-scenario.store';

let FX: W7Fixtures;
const ganttOf = (data: DashboardData | RoadmapScenarioAnswer): RoadmapGanttData =>
  data.widgets.find(w => w.widgetKey === 'roadmap.gantt')!.data as RoadmapGanttData;

/** The dashboard page, as far as the roadmap's scenario goes: the store, the live answer, the answer swapped in. */
@Component({
  standalone: true,
  imports: [RoadmapGanttWidgetComponent, RoadmapLoadByMonthWidgetComponent],
  providers: [RoadmapScenarioStore],
  template: `
    <app-roadmap-gantt-widget [state]="state()" [widgetRef]="ref" />
    <app-roadmap-load-by-month-widget [state]="loadState()" />
  `,
})
class PageHost {
  readonly store = inject(RoadmapScenarioStore);
  readonly live = signal<DashboardData>(FX.live);
  readonly ref: WidgetRef = { dashboardId: FX.ids.dashboard, widgetId: FX.ids.gantt };
  readonly asked: ScenarioAsk[] = [];
  answer = true;
  readonly state = computed<WidgetState<unknown>>(() => this.of(FX.ids.gantt));
  readonly loadState = computed<WidgetState<unknown>>(() => this.of(FX.ids.load));

  constructor() {
    this.store.attach({
      dashboardId: () => FX.ids.dashboard,
      options: () => ({ workspaceId: FX.office }),
      live: () => this.live(),
      ask: reason => { this.asked.push(reason); return Promise.resolve(this.answer); },
    });
  }

  private of(id: string): WidgetState<unknown> {
    const answered = this.store.active() ? this.store.answerOf(id) : undefined;
    const data = answered?.data ?? this.live().widgets.find(w => w.widgetId === id)!.data;
    return { data, loading: false, failed: false };
  }
}

/**
 * WO-2026-12 W-7 — scenario mode on `roadmap.gantt`: the switch only under the page's store (never the builder's preview);
 * with the mode off the widget draws exactly as without it; the banner on every roadmap widget; the handles after the first
 * answer; a drag redraws only the widget and asks once on the drop; the keys do what a drag does and ask after a pause;
 * days land on working days of the project's calendar (the holiday, the months drawn); rows stay in the live order;
 * nothing but the scenario's POST is sent. Answers: `api-fixtures-w7.json`.
 */
describe('Roadmap scenario mode (W-7)', () => {
  let http: HttpTestingController;
  let f: ComponentFixture<PageHost>;

  beforeEach(() => {
    FX = w7();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  const el = () => f.nativeElement as HTMLElement;
  const q = <T extends HTMLElement>(sel: string) => el().querySelector<T>(sel);
  const all = (sel: string) => [...el().querySelectorAll<HTMLElement>(sel)];
  const words = (e: Element | null) => (e?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const scenarioReq = (): TestRequest => http.expectOne(r => r.method === 'POST' && r.url.endsWith(`/widgets/${FX.ids.gantt}/scenario`));
  const none = () => http.expectNone(r => r.url.includes('/scenario'));
  const host = () => f.componentInstance;
  const sw = () => q<HTMLButtonElement>('#rm-scenario-switch');
  const endHandle = (projectCode: string) => all('.rm__handle--end').find(h => h.getAttribute('aria-label')!.includes(projectCode))!;
  const markHandle = (code: string) => all('.rm__handle--mark').find(h => h.getAttribute('aria-label')!.includes(code))!;
  const p1Code = () => ganttOf(FX.live).groups[0].rows[0].project.code;
  const g1Code = () => ganttOf(FX.live).groups[0].rows[0].milestones[0].code;
  /** The bar of a project, by its row's track. */
  const bar = (projectId: string) => q<HTMLElement>(`[data-rm-row="${projectId}"] .rm__bar`)!;
  const key = (target: HTMLElement, k: string, shiftKey = false) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: k, shiftKey, bubbles: true, cancelable: true }));
    f.detectChanges();
  };
  const pointer = (target: HTMLElement, type: string, clientX: number) => {
    target.dispatchEvent(new PointerEvent(type, { clientX, button: 0, pointerId: 7, bubbles: true, cancelable: true }));
    f.detectChanges();
  };

  function render(): void {
    f = TestBed.createComponent(PageHost);
    f.detectChanges();
  }

  /** The switch on, and the first answer (no moves: the calendars). */
  function on(): void {
    render();
    sw()!.click();
    f.detectChanges();
    scenarioReq().flush({ success: true, data: FX.start });
    f.detectChanges();
  }

  it('offers no switch without the page\'s store (the builder\'s preview) and draws exactly the same chart', () => {
    const preview = TestBed.createComponent(RoadmapGanttWidgetComponent);
    preview.componentRef.setInput('state', { data: ganttOf(FX.live), loading: false, failed: false });
    preview.componentRef.setInput('widgetRef', { dashboardId: FX.ids.dashboard, widgetId: FX.ids.gantt });
    preview.detectChanges();
    render();

    const previewEl = preview.nativeElement as HTMLElement;
    expect(previewEl.querySelector('#rm-scenario-switch')).toBeNull();
    expect(sw()).withContext('on the dashboard page').not.toBeNull();
    expect(sw()!.getAttribute('aria-checked')).toBe('false');
    const body = (root: HTMLElement) => root.querySelector('.dp__body')!.innerHTML.replace(/<!--[\s\S]*?-->/g, '');
    expect(body(q('app-roadmap-gantt-widget')!)).withContext('with the mode off, drawn exactly as without it').toBe(body(previewEl));
    expect(all('.rm-scn, .rm__handle, .rm__handles, .rm__ghost').length).toBe(0);
  });

  it('the switch asks for the scenario once, without moves; the banner is on every roadmap widget, the controls on this one', () => {
    render();
    sw()!.click();
    f.detectChanges();
    const req = scenarioReq();
    expect(req.request.body).toEqual({ moves: [] });
    expect(sw()!.getAttribute('aria-checked')).toBe('true');
    expect(all('.rm-scn').length).toBe(2);
    expect(words(q('.rm-scn__status'))).toBe('Working out the figures…');
    expect(all('.rm__handle').length).withContext('no handles before the calendars').toBe(0);
    req.flush({ success: true, data: FX.start });
    f.detectChanges();

    expect(words(q('app-roadmap-gantt-widget .rm-scn__lead'))).toBe('Scenario — not saved. Live plans are unchanged.');
    expect(words(q('app-roadmap-load-by-month-widget .rm-scn__lead'))).toBe('Scenario — not saved. Live plans are unchanged.');
    expect(words(q('app-roadmap-gantt-widget .rm-scn__when'))).toMatch(/^· Worked out \d{1,2} \w{3} \d{4}, \d{2}:\d{2}$/);
    expect(q('app-roadmap-load-by-month-widget .rm-scn__tools')).toBeNull();
    expect(all('.rm__handle--end').length).toBe(2);
    expect(all('.rm__handle--mark').length).toBe(2);
  });

  it('the handles are sliders with their day in words and the keys described', () => {
    on();
    const h = endHandle(p1Code());
    expect(h.getAttribute('role')).toBe('slider');
    expect(h.tabIndex).toBe(0);
    expect(h.getAttribute('aria-label')).toBe(`Planned end of ${p1Code()} ${ganttOf(FX.live).groups[0].rows[0].project.name}`);
    expect(h.getAttribute('aria-valuetext')).toBe('2 Mar 2027');
    const hint = q(`#${h.getAttribute('aria-describedby')}`);
    expect(words(hint)).toContain('arrow keys: one working day each');
    expect(markHandle(g1Code()).getAttribute('aria-label')).toBe(`Gate ${g1Code()} ${ganttOf(FX.live).groups[0].rows[0].milestones[0].name} of ${p1Code()}`);
  });

  it('a key moves at once on screen and asks once after a pause; Shift a week; Home back to the plan', fakeAsync(() => {
    on();
    const before = bar(FX.ids.p1).style.width;
    key(endHandle(p1Code()), 'ArrowRight');
    expect(host().store.dateOf(projectKey(FX.ids.p1))).toBe('2027-03-03');
    expect(bar(FX.ids.p1).style.width).withContext('drawn at once').not.toBe(before);
    expect(endHandle(p1Code()).getAttribute('aria-valuetext')).toBe('3 Mar 2027, moved from 2 Mar 2027');
    expect(q('.rm__ghost--end')).withContext('the live plan\'s end').not.toBeNull();
    key(endHandle(p1Code()), 'ArrowRight', true);
    expect(host().store.dateOf(projectKey(FX.ids.p1))).toBe('2027-03-10');
    none();
    tick(KEY_PAUSE_MS);
    const req = scenarioReq();
    expect(req.request.body.moves).toEqual([{ projectId: FX.ids.p1, newDate: '2027-03-10' }]);
    req.flush({ success: true, data: FX.start });
    f.detectChanges();
    expect(words(q('[aria-live="polite"]'))).toContain('10 Mar 2027 in the scenario, 6 working days later than planned (planned 2 Mar 2027)');

    key(endHandle(p1Code()), 'Home');
    expect(host().store.dateOf(projectKey(FX.ids.p1))).toBeNull();
    tick(KEY_PAUSE_MS);
    expect(scenarioReq().request.body.moves).toEqual([]);
    flush();
  }));

  it('a day off is stepped over: the holiday by the arrow, a weekend by Page Down', fakeAsync(() => {
    on();
    host().store.move(milestoneKey(FX.ids.g1), '2027-01-19');
    scenarioReq().flush({ success: true, data: FX.start });
    f.detectChanges();
    key(markHandle(g1Code()), 'ArrowRight');
    expect(host().store.dateOf(milestoneKey(FX.ids.g1))).withContext(`${FX.holiday} is the holiday`).toBe('2027-01-21');
    key(markHandle(g1Code()), 'PageDown');
    expect(host().store.dateOf(milestoneKey(FX.ids.g1))).toBe('2027-01-14');
    tick(KEY_PAUSE_MS);
    expect(scenarioReq().request.body.moves).toEqual([{ milestoneId: FX.ids.g1, newDate: '2027-01-14' }]);
    flush();
  }));

  it('a legacy date on a Sunday steps onto the next working day', fakeAsync(() => {
    on();
    expect(markHandle(g1Code()).getAttribute('aria-valuetext')).toBe('3 Jan 2027');
    key(markHandle(g1Code()), 'ArrowRight');
    expect(host().store.dateOf(milestoneKey(FX.ids.g1))).toBe('2027-01-04');
    tick(KEY_PAUSE_MS);
    scenarioReq().flush({ success: true, data: FX.start });
    flush();
  }));

  it('a project\'s end stops at the last working day of the months drawn', fakeAsync(() => {
    on();
    for (let i = 0; i < 60; i++) key(endHandle(p1Code()), 'PageUp');
    expect(host().store.dateOf(projectKey(FX.ids.p1))).toBe('2027-12-31');   // a Friday, the range's last day
    tick(KEY_PAUSE_MS);
    scenarioReq().flush({ success: true, data: FX.start });
    flush();
  }));

  it('a project\'s end stops at its planned start (Sunday 11 October; never the months\' first day)', fakeAsync(() => {
    on();
    for (let i = 0; i < 40; i++) key(endHandle(p1Code()), 'PageDown');
    const day = host().store.dateOf(projectKey(FX.ids.p1))!;
    expect(day >= '2026-10-11' && day <= '2026-10-12').withContext(day).toBeTrue();
    tick(KEY_PAUSE_MS);
    scenarioReq().flush({ success: true, data: FX.start });
    flush();
  }));

  it('a drag redraws only the widget and asks once, on the drop', () => {
    on();
    const h = endHandle(p1Code());
    const g = ganttOf(FX.live);
    const days = roadmapScale('quarter', g.rangeFrom, g.rangeTo).days;
    const px = h.parentElement!.getBoundingClientRect().width / days;
    const before = bar(FX.ids.p1).style.width;

    pointer(h, 'pointerdown', 500);
    pointer(h, 'pointermove', 500 + 2 * px);
    pointer(h, 'pointermove', 500 + 5 * px);   // Sunday 7 March → Friday 5
    expect(bar(FX.ids.p1).style.width).not.toBe(before);
    expect(h.classList).toContain('is-dragging');
    expect(host().store.dateOf(projectKey(FX.ids.p1))).withContext('nothing moved in the scenario yet').toBeNull();
    none();

    pointer(h, 'pointerup', 500 + 5 * px);
    const req = scenarioReq();
    expect(req.request.body.moves).toEqual([{ projectId: FX.ids.p1, newDate: '2027-03-05' }]);
    req.flush({ success: true, data: FX.start });
  });

  it('Escape cancels a drag: the bar goes back, nothing is asked', () => {
    on();
    const h = endHandle(p1Code());
    const before = bar(FX.ids.p1).style.width;
    pointer(h, 'pointerdown', 500);
    pointer(h, 'pointermove', 700);
    key(h, 'Escape');
    expect(bar(FX.ids.p1).style.width).toBe(before);
    pointer(h, 'pointerup', 700);
    none();
    expect(words(q('[aria-live="polite"]'))).toBe('Move cancelled.');
  });

  it('draws the answer: the server\'s moved days, the ghosts of the live plan, the moves in the row\'s words', () => {
    on();
    host().store.move(projectKey(FX.ids.p1), FX.moves.p1End);
    host().store.move(milestoneKey(FX.ids.g1), FX.moves.g1Due);
    http.match(r => r.url.includes('/scenario')).filter(r => !r.cancelled).forEach(r => r.flush({ success: true, data: FX.moved }));
    f.detectChanges();
    expect(all('.rm__ghost--end').length).toBe(1);
    expect(all('.rm__ghost--mark').length).toBe(1);
    const rowWords = words(q(`[data-rm-row="${FX.ids.p1}"]`)!.parentElement!.querySelector('.visually-hidden'));
    expect(rowWords).toContain('In the scenario the planned end moves from 2 Mar 2027 to 17 Mar 2027');
    expect(rowWords).toContain(`${g1Code()} moves from 3 Jan 2027 to 21 Jan 2027`);
    expect(words(q('.rm-scn__facts'))).toContain('2 moves in this scenario.');
  });

  it('keeps the rows where the live plan has them, whatever order the answer has', () => {
    const flat = (g: RoadmapGanttData, reverse: boolean) => {
      const rows = g.groups.flatMap(x => x.rows);
      g.groupBy = 'none';
      g.groups = [{ ...g.groups[0], key: 'all', label: 'All projects', rows: reverse ? rows.reverse() : rows, count: rows.length }];
    };
    flat(ganttOf(FX.live), false);
    flat(ganttOf(FX.start), true);
    on();
    const drawn = all('[data-rm-row]').map(e => e.dataset['rmRow']);
    expect(drawn).toEqual([FX.ids.p1, FX.ids.p2]);
  });

  it('off with moves asks; kept on "keep", ended on "end", the focus back on the switch', async () => {
    on();
    host().store.move(projectKey(FX.ids.p1), FX.moves.p1End);
    scenarioReq().flush({ success: true, data: FX.moved });
    f.detectChanges();

    host().answer = false;
    sw()!.click();
    await f.whenStable();
    f.detectChanges();
    expect(host().asked).toEqual(['end']);
    expect(host().store.active()).toBeTrue();

    host().answer = true;
    sw()!.click();
    await f.whenStable();
    f.detectChanges();
    expect(host().store.active()).toBeFalse();
    expect(sw()!.getAttribute('aria-checked')).toBe('false');
    expect(all('.rm-scn, .rm__handle').length).toBe(0);
    expect(document.activeElement).toBe(sw());
  });

  it('"Back to the plan" drops every move with one request; a failure is said with "Try again"', () => {
    on();
    host().store.move(projectKey(FX.ids.p1), FX.moves.p1End);
    scenarioReq().flush({ success: true, data: FX.moved });
    f.detectChanges();
    q<HTMLButtonElement>('.rm-scn__reset')!.click();
    f.detectChanges();
    const req = scenarioReq();
    expect(req.request.body.moves).toEqual([]);
    req.flush({ message: 'Something went wrong.' }, { status: 500, statusText: 'Server Error' });
    f.detectChanges();
    expect(words(q('.rm-scn__status'))).toContain('The scenario could not be worked out.');
    q<HTMLButtonElement>('.rm-scn__retry')!.click();
    scenarioReq().flush({ success: true, data: FX.start });
  });
});
