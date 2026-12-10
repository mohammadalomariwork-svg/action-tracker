import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';

import { DashboardData, DashboardDataOptions } from '../../../../models/dashboard-widget.model';
import { RoadmapGanttData, RoadmapScenarioAnswer } from '../../../../models/roadmap-widget.model';
import { W7Fixtures, w7 } from '../../../../shared/testing/w7-fixtures';
import { KEY_PAUSE_MS, RoadmapScenarioStore, ScenarioAsk, milestoneKey, projectKey } from './roadmap-scenario.store';

/**
 * WO-2026-12 W-7 — the page's scenario: nothing saved (no request but the scenario's POST, nothing in storage), one request
 * per finished move (a drop at once, keys after a pause), the moves kept and worked out again on a new view of the page,
 * the server's days taken, another dashboard ends it, turning it off with moves asks. Answers: `api-fixtures-w7.json`.
 */
describe('RoadmapScenarioStore (W-7)', () => {
  let fx: W7Fixtures;
  let http: HttpTestingController;
  let store: RoadmapScenarioStore;
  let dashboardId: ReturnType<typeof signal<string | undefined>>;
  let options: ReturnType<typeof signal<DashboardDataOptions>>;
  let live: ReturnType<typeof signal<DashboardData | null>>;
  let asked: ScenarioAsk[];
  let answer: boolean;

  beforeEach(() => {
    fx = w7();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), RoadmapScenarioStore] });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(RoadmapScenarioStore);
    dashboardId = signal<string | undefined>(fx.ids.dashboard);
    options = signal<DashboardDataOptions>({ workspaceId: fx.office, year: 2027 });
    live = signal<DashboardData | null>(fx.live);
    asked = [];
    answer = true;
    store.attach({
      dashboardId: () => dashboardId(), options: () => options(), live: () => live(),
      ask: reason => { asked.push(reason); return Promise.resolve(answer); },
    });
  });
  afterEach(() => http.verify());

  const ref = () => ({ dashboardId: fx.ids.dashboard, widgetId: fx.ids.gantt });
  const scenarioUrl = () => `/dashboards/${fx.ids.dashboard}/widgets/${fx.ids.gantt}/scenario`;
  const expectScenario = (): TestRequest => http.expectOne(r => r.method === 'POST' && r.url.endsWith(scenarioUrl()));
  const flush = (req: TestRequest, data: RoadmapScenarioAnswer) => req.flush({ success: true, data });
  const p1 = () => projectKey(fx.ids.p1);
  const g1 = () => milestoneKey(fx.ids.g1);

  function started(): void {
    store.start(ref());
    flush(expectScenario(), fx.start);
  }

  it('starts with one request without moves, the page\'s workspace and context but no year, and brings the calendars', () => {
    const storage = [localStorage.length, sessionStorage.length];
    store.start(ref());
    const req = expectScenario();
    expect(req.request.body).toEqual({ moves: [] });
    expect(req.request.params.get('workspaceId')).toBe(fx.office);
    expect(req.request.params.has('year')).withContext('the scenario takes no year').toBeFalse();
    expect(store.pending()).toBeTrue();
    flush(req, fx.start);

    expect(store.active()).toBeTrue();
    expect(store.pending()).toBeFalse();
    expect(store.answer()?.widgets.map(w => w.widgetKey)).toEqual(['roadmap.gantt', 'roadmap.load-by-month', 'roadmap.watch-list']);
    const rules = store.calendars().get(fx.ids.p1)!;
    expect(rules.isWorkingDay(fx.holiday)).withContext('the office\'s holiday').toBeFalse();
    expect(rules.isWorkingDay('2027-01-21')).toBeTrue();
    expect([localStorage.length, sessionStorage.length]).withContext('nothing stored').toEqual(storage);
  });

  it('reads the planned days and the rows\' order from the page\'s live answer', () => {
    started();
    expect(store.plannedDay(p1())).toBe('2027-03-02');
    expect(store.plannedDay(g1())).toBe('2027-01-03');
    expect([...store.liveOrder().keys()]).toEqual([fx.ids.p1, fx.ids.p2]);
  });

  it('a drop asks at once with every move; the same day again asks nothing; the planned day is no move', () => {
    started();
    store.move(p1(), '2027-03-17');
    let req = expectScenario();
    expect(req.request.body).toEqual({ moves: [{ projectId: fx.ids.p1, newDate: '2027-03-17' }] });
    flush(req, fx.moved);

    store.move(p1(), '2027-03-17');
    http.expectNone(r => r.url.endsWith(scenarioUrl()));

    store.move(g1(), '2027-01-21');
    req = expectScenario();
    expect(req.request.body.moves).toEqual([
      { projectId: fx.ids.p1, newDate: '2027-03-17' }, { milestoneId: fx.ids.g1, newDate: '2027-01-21' },
    ]);
    flush(req, fx.moved);
    expect(store.moveCount()).toBe(2);

    store.move(p1(), '2027-03-02');   // the plan's day
    req = expectScenario();
    expect(req.request.body.moves).toEqual([{ milestoneId: fx.ids.g1, newDate: '2027-01-21' }]);
    flush(req, fx.moved);
    expect(store.dateOf(p1())).toBeNull();
  });

  it('key presses wait for a pause: one request for three presses', fakeAsync(() => {
    started();
    store.move(p1(), '2027-03-03', true);
    tick(KEY_PAUSE_MS - 100);
    store.move(p1(), '2027-03-04', true);
    tick(KEY_PAUSE_MS - 100);
    store.move(p1(), '2027-03-05', true);
    http.expectNone(r => r.url.endsWith(scenarioUrl()));
    expect(store.dateOf(p1())).withContext('drawn at once').toBe('2027-03-05');
    tick(KEY_PAUSE_MS);
    const req = expectScenario();
    expect(req.request.body.moves).toEqual([{ projectId: fx.ids.p1, newDate: '2027-03-05' }]);
    flush(req, fx.start);
  }));

  it('a new view of the page keeps the moves and works them out on it; the answer is stale until then', () => {
    started();
    store.move(p1(), '2027-03-17');
    flush(expectScenario(), fx.moved);

    options.set({ workspaceId: fx.office, rag: 'Red' });
    store.reload();
    expect(store.stale()).toBeTrue();
    const req = expectScenario();
    expect(req.request.params.get('rag')).toBe('Red');
    expect(req.request.body.moves).toEqual([{ projectId: fx.ids.p1, newDate: '2027-03-17' }]);
    flush(req, fx.moved);
    expect(store.stale()).toBeFalse();
    expect(store.moveCount()).toBe(1);
  });

  it('takes the day the server placed a move on', () => {
    started();
    store.move(g1(), '2027-01-22');
    const placed = w7().moved;   // the server answers 21 January for it
    flush(expectScenario(), placed);
    expect(store.dateOf(g1())).toBe('2027-01-21');
  });

  it('keeps a move the server did not apply in this view (its project filtered out) for the next view', () => {
    started();
    store.move(p1(), '2027-03-17');
    const none = w7().start;   // nothing applied
    flush(expectScenario(), none);
    expect(store.dateOf(p1())).toBe('2027-03-17');
  });

  it('a failure is kept for the banner with the server\'s reason; Try again asks again', () => {
    started();
    store.move(p1(), '2027-03-17');
    expectScenario().flush({ success: false, message: 'Only the portfolio roadmap runs a scenario.' }, { status: 400, statusText: 'Bad Request' });
    expect(store.error()).toBe('Only the portfolio roadmap runs a scenario.');
    expect(store.pending()).toBeFalse();
    store.retry();
    flush(expectScenario(), fx.moved);
    expect(store.error()).toBeNull();
  });

  it('another dashboard ends it: nothing is asked for the old one', () => {
    started();
    store.move(p1(), '2027-03-17');
    flush(expectScenario(), fx.moved);
    dashboardId.set('11111111-2222-4333-8444-555555555555');
    store.reload();
    expect(store.active()).toBeFalse();
    expect(store.moveCount()).toBe(0);
  });

  it('turning it off with moves asks; "keep" keeps them, "end" drops them', async () => {
    started();
    store.move(p1(), '2027-03-17');
    flush(expectScenario(), fx.moved);

    answer = false;
    expect(await store.end()).toBeFalse();
    expect(asked).toEqual(['end']);
    expect(store.active()).toBeTrue();

    answer = true;
    expect(await store.end()).toBeTrue();
    expect(store.active()).toBeFalse();
    expect(store.answer()).toBeNull();
  });

  it('turning it off without moves asks nothing', async () => {
    started();
    expect(await store.end()).toBeTrue();
    expect(asked).toEqual([]);
  });

  it('a move while it is off does nothing', () => {
    store.move(p1(), '2027-03-17');
    expect(store.moveCount()).toBe(0);
  });

  it('the answer\'s gantt carries the scenario block; the live answer has none', () => {
    started();
    const liveGantt = fx.live.widgets.find(w => w.widgetKey === 'roadmap.gantt')!.data as RoadmapGanttData;
    expect('scenario' in liveGantt).toBeFalse();
    const moved = fx.moved.widgets.find(w => w.widgetKey === 'roadmap.gantt')!.data as RoadmapGanttData;
    expect(moved.scenario?.applied.length).toBe(2);
  });
});
