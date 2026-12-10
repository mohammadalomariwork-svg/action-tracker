import { ComponentFixture, TestBed } from '@angular/core/testing';
import { computed, signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';

import { ActionPriority, ActionSource, ActionStatus } from '../../../../core/models/action-item.model';
import { DashboardContextValues, WidgetKey, WidgetRef, WidgetState } from '../../../../models/dashboard-widget.model';
import { ActionDrill, WidgetDrill } from '../../shared/drilldown.model';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WIDGET_REGISTRY } from '../widget-registry';
import { isWidgetEmpty } from '../widget-empty';
import { w4 } from '../../../../shared/testing/w4-fixtures';
import {
  ALL_CHOICES, BOARD_STATUSES, OFFICE_CREATORS_NOTE, anyChoice, boardColumns, ownerGroups, trackerFilter, trackerSheet,
} from './office-tracker-parts';

// WO-2026-12 W-4: the office action tracker widgets draw the server's figures; every figure lists exactly its items through
// the widget's /items (the action-item list with `createdByOfficeOf`); the tracker lists through that same route and no
// other — its Board is read-only; texts are text only; the foot says who "the office" is (AM-2).

type AnyWidget = DashboardWidget<unknown>;
const OFFICE = 'a4000000-0000-4000-8000-000000000001';
const REF: WidgetRef = { dashboardId: 'dash-1', widgetId: 'wid-1' } as WidgetRef;
const ITEMS_URL = '/dashboards/dash-1/widgets/wid-1/items';

interface FakeNavigator {
  scope: ReturnType<typeof signal<{ workspaceId?: string; context: DashboardContextValues }>>;
  value: object;
}

function fakeNavigator(): FakeNavigator {
  const scope = signal<{ workspaceId?: string; context: DashboardContextValues }>({ workspaceId: OFFICE, context: {} });
  return {
    scope,
    value: { tracker: computed(() => null), departmentDrillOffered: computed(() => false), listScope: scope },
  };
}

function setUp(navigator?: FakeNavigator) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
      ...(navigator ? [{ provide: DashboardNavigator, useValue: navigator.value }] : []),
    ],
  });
}

function create(key: WidgetKey, data: unknown, opts: { settings?: object; ref?: WidgetRef } = {})
  : { f: ComponentFixture<AnyWidget>; drills: WidgetDrill[] } {
  const f = TestBed.createComponent(WIDGET_REGISTRY.get(key)!.component) as ComponentFixture<AnyWidget>;
  f.componentRef.setInput('state', { data, loading: false, failed: false } as WidgetState<unknown>);
  f.componentRef.setInput('settings', opts.settings ?? {});
  if (opts.ref) f.componentRef.setInput('widgetRef', opts.ref);
  f.detectChanges();
  const drills: WidgetDrill[] = [];
  f.componentInstance.drill.subscribe(d => drills.push(d));
  return { f, drills };
}

const el = (f: ComponentFixture<unknown>) => f.nativeElement as HTMLElement;
const text = (f: ComponentFixture<unknown>) => el(f).textContent!.replace(/\s+/g, ' ').trim();
const all = (f: ComponentFixture<unknown>, selector: string) => [...el(f).querySelectorAll(selector)] as HTMLElement[];
const words = (e: Element | null | undefined) => (e?.textContent ?? '').replace(/\s+/g, ' ').trim();
const buttonByText = (f: ComponentFixture<unknown>, t: string) =>
  all(f, 'button').find(b => words(b) === t) as HTMLButtonElement;
const last = <T>(xs: T[]) => xs[xs.length - 1];
const asAction = (d: WidgetDrill) => d as ActionDrill & { widget?: WidgetRef };

describe('Office action tracker widgets (WO-2026-12 W-4)', () => {
  // ── The pure parts ─────────────────────────────────────────────────────────

  describe('trackerFilter', () => {
    it('is the office only without a choice', () => {
      expect(trackerFilter(OFFICE, ALL_CHOICES)).toEqual({ createdByOfficeOf: OFFICE });
      expect(trackerFilter(null, ALL_CHOICES)).toEqual({});
    });

    it('maps each choice to the list\'s own filter', () => {
      expect(trackerFilter(OFFICE, { ...ALL_CHOICES, status: 'open' })).toEqual({ createdByOfficeOf: OFFICE, openOnly: true });
      expect(trackerFilter(OFFICE, { ...ALL_CHOICES, status: 'overdue' })).toEqual({ createdByOfficeOf: OFFICE, overdueOnly: true });
      expect(trackerFilter(OFFICE, { ...ALL_CHOICES, status: String(ActionStatus.Overdue) }))
        .toEqual({ createdByOfficeOf: OFFICE, status: ActionStatus.Overdue });
      expect(trackerFilter(OFFICE, {
        status: String(ActionStatus.Done), source: String(ActionSource.Email), priority: String(ActionPriority.High), owner: 'u-sara',
      })).toEqual({
        createdByOfficeOf: OFFICE, status: ActionStatus.Done, source: ActionSource.Email, priority: ActionPriority.High,
        assigneeId: 'u-sara',
      });
    });

    it('ignores a value the selects do not offer', () => {
      expect(trackerFilter(OFFICE, { ...ALL_CHOICES, status: '99', source: '9', priority: 'x' })).toEqual({ createdByOfficeOf: OFFICE });
    });
  });

  it('boardColumns: every status in the board\'s order (empty ones too), each item once under its own', () => {
    const cols = boardColumns(w4().all.items);
    expect(cols.map(c => c.label)).toEqual(['To Do', 'In Progress', 'In Review', 'Overdue', 'Done', 'Deferred', 'Cancelled']);
    expect(cols.map(c => c.items.map(i => i.actionId))).toEqual([
      ['ACT-2026-0502'], ['ACT-2026-0501'], [], ['ACT-2026-0503'], ['ACT-2026-0504'], [], [],
    ]);
    expect(BOARD_STATUSES.map(s => s.code)).toEqual([1, 2, 3, 5, 4, 6, 7]);
  });

  it('ownerGroups: a shared item under each owner, owners by name, the unassigned last', () => {
    const groups = ownerGroups(w4().all.items);
    expect(groups.map(g => [g.name, g.items.map(i => i.actionId), g.open])).toEqual([
      ['Mariam <Al Ali>', ['ACT-2026-0501', 'ACT-2026-0503'], 2],
      ['Sara Khan', ['ACT-2026-0501', 'ACT-2026-0502'], 2],
      ['Unassigned', ['ACT-2026-0504'], 0],
    ]);
    expect(last(groups).userId).toBeNull();
  });

  it('ownerGroups: by name whatever order the list gives or the ids would give', () => {
    // "Aisha Khan" (u-sara) comes before "Mariam <Al Ali>" (u-mariam) by name, after her by id; the list meets Mariam first.
    const items = w4().all.items.map(i => ({
      ...i, assignees: i.assignees.map(a => a.userId === 'u-sara' ? { ...a, fullName: 'Aisha Khan' } : a),
    }));
    const byId = new Map(items.map(i => [i.actionId, i]));
    const order = ['ACT-2026-0503', 'ACT-2026-0501', 'ACT-2026-0502', 'ACT-2026-0504'].map(id => byId.get(id)!);
    expect(ownerGroups(order).map(g => [g.name, g.items.map(i => i.actionId)])).toEqual([
      ['Aisha Khan', ['ACT-2026-0501', 'ACT-2026-0502']],
      ['Mariam <Al Ali>', ['ACT-2026-0503', 'ACT-2026-0501']],
      ['Unassigned', ['ACT-2026-0504']],
    ]);
  });

  it('anyChoice: any one filter set — the owner too — counts as a choice', () => {
    expect(anyChoice(ALL_CHOICES)).toBeFalse();
    expect(anyChoice({ ...ALL_CHOICES, status: 'open' })).toBeTrue();
    expect(anyChoice({ ...ALL_CHOICES, source: String(ActionSource.Meeting) })).toBeTrue();
    expect(anyChoice({ ...ALL_CHOICES, priority: String(ActionPriority.Low) })).toBeTrue();
    expect(anyChoice({ ...ALL_CHOICES, owner: 'u-sara' })).toBeTrue();
  });

  it('trackerSheet: the action, then the columns shown, every row given; days as yyyy-MM-dd, texts as text', () => {
    const { rows, fileName } = trackerSheet(w4().tracker, w4().all.items);
    expect(rows[0]).toEqual(['Action', 'ID', 'Department', 'Owner', 'Source', 'Priority', 'Assigned', 'Planned end',
      'Days overdue', 'Status', 'Last update', 'Project']);
    expect(rows[1]).toEqual(['Sign the <vendor> & data contract', 'ACT-2026-0501', 'Digital Services',
      'Mariam <Al Ali>; Sara Khan', 'Meeting', 'Critical', '2026-11-03', '2026-11-30', 9, 'In Progress', '2026-12-02', 'ERP upgrade']);
    expect(rows[4]).toEqual(['Close the budget review', 'ACT-2026-0504', 'Finance', 'Unassigned', 'Project milestone', 'Low',
      '2026-11-10', '2026-12-05', 0, 'Done', 'None', 'Budget tool']);
    expect(rows.length).toBe(5);
    expect(fileName).toBe('Office actions Office of the President 2026-12-09.xlsx');

    const board = trackerSheet(w4().trackerBoard, w4().all.items);
    expect(board.rows[0]).toEqual(['Action', 'Status', 'Owner']);
  });

  // ── office.actions-stats ───────────────────────────────────────────────────

  describe('office.actions-stats', () => {
    beforeEach(() => setUp());

    it('draws the tiles in the order chosen, with the server\'s figures', () => {
      const { f } = create('office.actions-stats', w4().stats);
      expect(all(f, '.ds__label').map(words)).toEqual([
        'Open', 'Overdue', 'Due this week', 'On-time closure', 'Average days to close', 'Extension requests',
      ]);
      expect(all(f, '.ds__value').map(words)).toEqual(['6', '2', '1', '75%', '11.5', '1']);
      const details = all(f, '.ds__detail').map(words);
      expect(details[1]).toBe('33.3% of open');
      expect(details[3]).toBe('3 of 4 on time · target 80%, below target');
      expect(details[4]).toBe('4 closures · target 14 days, target met');

      const chosen = create('office.actions-stats', w4().statsChosen).f;
      expect(all(chosen, '.ds__label').map(words)).toEqual(['On-time closure', 'Overdue']);
      expect(all(chosen, '.ds__value').map(words)[0]).toBe('—');
      expect(all(chosen, '.ds__detail').map(words)[0]).toBe('None judged in the period · target 80%');
    });

    it('marks a missed target as danger and a met one not', () => {
      const { f } = create('office.actions-stats', w4().stats);
      const tiles = all(f, 'button.ds');
      expect(tiles[3].classList).toContain('ds--danger');      // 75% < 80%
      expect(tiles[4].classList).not.toContain('ds--danger');  // 11.5 ≤ 14
      expect(tiles[1].classList).toContain('ds--danger');      // 2 overdue
    });

    it('each tile lists its own items through the widget\'s route', () => {
      const { f, drills } = create('office.actions-stats', w4().stats, { ref: REF });
      all(f, 'button.ds').forEach(b => b.click());
      const lists = drills.map(asAction);
      expect(lists.every(d => d.kind === 'actions' && d.widget === REF && d.filter.createdByOfficeOf === OFFICE)).toBeTrue();
      const withoutOffice = (filter: object) => {
        const copy = { ...filter } as Record<string, unknown>;
        delete copy['createdByOfficeOf'];
        return copy;
      };
      expect(lists.map(d => withoutOffice(d.filter))).toEqual([
        { openOnly: true }, { overdueOnly: true }, { dueBucket: 'next7' }, {}, {}, {},
      ]);
      expect(lists.map(d => d.measure ?? null)).toEqual([null, null, null, 'onTime', 'daysToClose', 'extensionRequest']);
      expect(lists.every(d => !d.context)).toBeTrue();   // the page's context applies, nothing of the widget's own
    });

    it('says the period, the not-judged closures and who the office is (AM-2)', () => {
      const { f } = create('office.actions-stats', w4().stats);
      const foot = words(el(f).querySelector('.os-foot'));
      expect(foot).toContain('closed since Sep 11, 2026 (the last 90 days)');
      expect(foot).toContain('closures before Nov 24, 2026 are counted, not judged');
      expect(foot).toContain(OFFICE_CREATORS_NOTE);
      expect(OFFICE_CREATORS_NOTE).toContain('VP role');
      expect(OFFICE_CREATORS_NOTE).toContain('now');

      const chosen = create('office.actions-stats', w4().statsChosen).f;
      expect(words(el(chosen).querySelector('.os-foot'))).not.toContain('not judged');
    });

    it('shows only the office\'s sentence when not ready', () => {
      const { f } = create('office.actions-stats', w4().statsChoose);
      expect(all(f, 'app-dash-stat').length).toBe(0);
      expect(text(f)).toContain(w4().statsChoose.message!);
    });
  });

  // ── office.actions-by-owner ────────────────────────────────────────────────

  describe('office.actions-by-owner', () => {
    beforeEach(() => setUp());

    it('draws the owners in the server\'s order with department, open, overdue and a load bar', () => {
      const { f } = create('office.actions-by-owner', w4().byOwner);
      const rows = all(f, '.obo__row');
      expect(rows.map(r => words(r.querySelector('.row-btn')))).toEqual(['Mariam <Al Ali>', 'Sara Khan']);
      expect(rows.map(r => words(r.querySelector('small')))).toEqual(['Digital Services +1', 'Finance']);
      const widths = rows.map(r => parseFloat((r.querySelector('.obo__fill') as HTMLElement).style.width));
      expect(widths[0]).toBe(100);
      expect(widths[1]).toBeCloseTo(66.67, 1);   // 2 of the busiest owner's 3
      expect(rows.map(r => [...r.querySelectorAll('.fig')].map(words))).toEqual([['3', '1'], ['2', '1']]);
      expect(rows[0].querySelector('.fig')!.getAttribute('aria-label')).toBe('3 open office actions of Mariam <Al Ali>');
    });

    it('says a shared action counts for each owner, how many owners there are, and who the office is', () => {
      const { f } = create('office.actions-by-owner', w4().byOwner);
      const foot = words(el(f).querySelector('.obo__foot'));
      expect(foot).toContain('Top 2 of 3 owners · 5 open actions');
      expect(foot).toContain('A shared action counts for each of its owners.');
      expect(foot).toContain(OFFICE_CREATORS_NOTE);
    });

    it('an owner\'s figures list that owner\'s open or overdue office actions', () => {
      const { f, drills } = create('office.actions-by-owner', w4().byOwner, { ref: REF });
      const figs = all(f, '.obo__row')[1].querySelectorAll('.fig');
      (figs[0] as HTMLButtonElement).click();
      (figs[1] as HTMLButtonElement).click();
      expect(drills.map(d => asAction(d).filter)).toEqual([
        { createdByOfficeOf: OFFICE, assigneeId: 'u-sara', openOnly: true },
        { createdByOfficeOf: OFFICE, assigneeId: 'u-sara', overdueOnly: true },
      ]);
      expect(drills.every(d => asAction(d).widget === REF)).toBeTrue();
    });

    it('says so when no open action has an owner', () => {
      const { f } = create('office.actions-by-owner', w4().byOwnerNone);
      expect(words(el(f).querySelector('.panel-empty'))).toBe('The office has no open action.');
    });
  });

  // ── office.actions-by-source ───────────────────────────────────────────────

  describe('office.actions-by-source', () => {
    beforeEach(() => setUp());

    it('draws the four sources in their order, each a button with its whole meaning', () => {
      const { f } = create('office.actions-by-source', w4().bySource);
      const bars = all(f, 'button.src-bar');
      expect(bars.map(b => words(b.querySelector('.src-bar__label')))).toEqual(['Meeting', 'E-mail', 'Manual', 'Project milestone']);
      expect(bars.map(b => words(b.querySelector('.src-bar__n')))).toEqual(['2', '1', '3', '0']);
      expect(bars[0].getAttribute('aria-label')).toBe('2 open office actions from Meeting');
      expect(words(el(f).querySelector('.panel-foot'))).toContain('6 open actions');
    });

    it('open only: a bar lists that source\'s open items; all in the period: those created in it', () => {
      const open = create('office.actions-by-source', w4().bySource, { ref: REF });
      all(open.f, 'button.src-bar')[2].click();
      expect(asAction(open.drills[0]).filter).toEqual({ createdByOfficeOf: OFFICE, source: ActionSource.Manual, openOnly: true });
      expect(asAction(open.drills[0]).measure).toBeUndefined();

      const period = create('office.actions-by-source', w4().bySourcePeriod, { ref: REF });
      expect(text(period.f)).toContain('Office actions created since Sep 11, 2026 (the last 90 days)');
      all(period.f, 'button.src-bar')[1].click();
      expect(asAction(period.drills[0]).filter).toEqual({ createdByOfficeOf: OFFICE, source: ActionSource.Email });
      expect(asAction(period.drills[0]).measure).toBe('created');
    });
  });

  // ── office.actions-closed-per-week ─────────────────────────────────────────

  describe('office.actions-closed-per-week', () => {
    beforeEach(() => setUp());

    it('draws a row per week, oldest first, the current one named; not judged only where there is one', () => {
      const { f } = create('office.actions-closed-per-week', w4().closedPerWeek);
      const rows = all(f, '.cpw__row');
      expect(rows.map(r => words(r.querySelector('.cpw__week')))).toEqual(['Nov 16', 'Nov 23', 'Nov 30', 'This week']);
      expect(rows.map(r => [...r.querySelectorAll('.fig')].map(words))).toEqual([['1', '0', '1'], ['2', '1'], ['0', '0'], ['1', '1']]);
      expect(rows[0].querySelectorAll('.fig')[2].getAttribute('aria-label'))
        .toBe('1 closed, not judged, the week of Nov 16 to Nov 22, 2026');
      expect(all(f, '.cpw-legend span').map(words)).toEqual(['On time', 'Late', 'Not judged']);
      expect(words(el(f).querySelector('.panel-foot'))).toContain('4 on time · 2 late · 1 not judged');
      expect(words(el(f).querySelector('.panel-foot'))).toContain('Closures before Nov 24, 2026 are counted, not judged.');
    });

    it('a figure lists that week\'s closures of its kind (actual end in the week, the D-5 measure)', () => {
      const { f, drills } = create('office.actions-closed-per-week', w4().closedPerWeek, { ref: REF });
      (last(all(f, '.cpw__row')).querySelectorAll('.fig')[1] as HTMLButtonElement).click();
      (all(f, '.cpw__row')[0].querySelectorAll('.fig')[2] as HTMLButtonElement).click();
      expect(drills.map(d => [asAction(d).filter, asAction(d).measure])).toEqual([
        [{ createdByOfficeOf: OFFICE, actualEndFrom: '2026-12-07', actualEndTo: '2026-12-13' }, 'late'],
        [{ createdByOfficeOf: OFFICE, actualEndFrom: '2026-11-16', actualEndTo: '2026-11-22' }, 'notJudged'],
      ]);
    });
  });

  // ── office.actions-tracker ─────────────────────────────────────────────────

  describe('office.actions-tracker', () => {
    let http: HttpTestingController;
    let nav: FakeNavigator;

    const items = () => http.match(r => r.url.endsWith(ITEMS_URL));
    const one = (): TestRequest => {
      const reqs = items();
      expect(reqs.length).withContext('one /items request').toBe(1);
      return reqs[0];
    };
    const params = (r: TestRequest) =>
      Object.fromEntries(r.request.params.keys().map(k => [k, r.request.params.get(k)]));

    describe('on a dashboard page', () => {
      beforeEach(() => {
        nav = fakeNavigator();
        setUp(nav);
        http = TestBed.inject(HttpTestingController);
      });
      afterEach(() => http.verify());

      it('lists one page through the widget\'s /items with the office, the page\'s workspace and context, soonest end first', () => {
        nav.scope.set({ workspaceId: OFFICE, context: { departmentId: 'a4000000-0000-4000-8000-0000000000d1', period: 'thisQuarter' } });
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        const req = one();
        expect(params(req)).toEqual({
          pageNumber: '1', pageSize: '2', sortBy: 'due', sortDescending: 'false', workspaceId: OFFICE,
          createdByOfficeOf: OFFICE, departmentId: 'a4000000-0000-4000-8000-0000000000d1', period: 'thisQuarter',
        });
        req.flush({ success: true, data: w4().page1 });
        f.detectChanges();

        expect(all(f, 'thead th').map(words)).toEqual(['Action', 'ID', 'Department', 'Owner', 'Source', 'Priority', 'Assigned',
          'Planned end', 'Days overdue', 'Status', 'Last update', 'Project']);
        const first = all(f, 'tbody tr')[0].querySelectorAll('td');
        expect(words(first[0].querySelector('a'))).toBe('Sign the <vendor> & data contract');
        expect(first[0].querySelector('a')!.innerHTML).not.toContain('<vendor>');
        expect(words(first[0].querySelector('.trk-ext'))).toBe('Extension requested');
        expect([...first].slice(1).map(words)).toEqual(['ACT-2026-0501', 'Digital Services', 'Mariam <Al Ali> +1', 'Meeting',
          'Critical', 'Nov 3, 2026', 'Nov 30, 2026', '9', 'In Progress', 'Dec 2, 2026', 'ERP upgrade']);
        expect(first[3].getAttribute('title')).toBe('Mariam <Al Ali>; Sara Khan');
        expect(words(all(f, 'tbody tr')[1].querySelectorAll('td')[10])).toBe('None');   // Last update
        expect(words(el(f).querySelector('.pager__where'))).toBe('Rows 1–2 of 4');
      });

      it('the next page keeps the rows until its answer comes, then shows it', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        buttonByText(f, 'Next').click();
        f.detectChanges();
        const req = one();
        expect(params(req)['pageNumber']).toBe('2');
        expect(el(f).querySelector('.trk-list')!.getAttribute('aria-busy')).toBe('true');
        expect(all(f, 'tbody tr').length).toBe(2);
        expect(buttonByText(f, 'Next')).toBeTruthy();   // the focus can stay on it
        req.flush({ success: true, data: w4().page2 });
        f.detectChanges();
        expect(all(f, 'tbody tr td:first-child a').map(words)).toEqual(['Book the move date', 'Close the budget review']);
        expect(words(el(f).querySelector('.pager__where'))).toBe('Rows 3–4 of 4');
        expect(buttonByText(f, 'Next').getAttribute('aria-disabled')).toBe('true');
      });

      it('a filter lists the list\'s own filter from the first page', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        const selects = all(f, '.trk-filter select') as HTMLSelectElement[];
        expect(all(f, '.trk-filter span').map(words)).toEqual(['Status', 'Source', 'Priority', 'Owner']);
        expect([...selects[3].options].map(o => o.text)).toEqual(['All owners', 'Mariam <Al Ali> (2 open)', 'Sara Khan (2 open)']);

        selects[0].value = 'overdue';
        selects[0].dispatchEvent(new Event('change'));
        f.detectChanges();
        let p = params(one());
        expect([p['overdueOnly'], p['pageNumber'], p['createdByOfficeOf']]).toEqual(['true', '1', OFFICE]);

        selects[3].value = 'u-sara';
        selects[3].dispatchEvent(new Event('change'));
        f.detectChanges();
        const req = one();
        p = params(req);
        expect([p['overdueOnly'], p['assigneeId']]).toEqual(['true', 'u-sara']);
        req.flush({ success: true, data: { ...w4().page1, items: [], totalCount: 0 } });
        f.detectChanges();
        expect(words(el(f).querySelector('.panel-empty'))).toBe('No office action matches the filters.');
        expect(words(el(f).querySelector('.panel-foot'))).toContain('0 actions match the filters');

        buttonByText(f, 'Clear filters').click();
        f.detectChanges();
        p = params(one());
        expect(p['overdueOnly']).toBeUndefined();
        expect(p['assigneeId']).toBeUndefined();
      });

      it('a filter chosen on a later page starts again at the first page', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        buttonByText(f, 'Next').click();
        f.detectChanges();
        one().flush({ success: true, data: w4().page2 });
        f.detectChanges();

        const status = all(f, '.trk-filter select')[0] as HTMLSelectElement;
        status.value = 'open';
        status.dispatchEvent(new Event('change'));
        f.detectChanges();
        const p = params(one());
        expect([p['openOnly'], p['pageNumber']]).toEqual(['true', '1']);
      });

      it('Export to Excel writes every row of the filters chosen, not only the page shown', async () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        const write = spyOn(f.componentInstance as unknown as { writeFile: () => Promise<void> }, 'writeFile').and.resolveTo();

        buttonByText(f, 'Export to Excel').click();
        const req = one();
        expect([params(req)['pageNumber'], params(req)['pageSize'], params(req)['createdByOfficeOf']]).toEqual(['1', '100', OFFICE]);
        req.flush({ success: true, data: w4().all });
        await f.whenStable();

        expect(write).toHaveBeenCalledTimes(1);
        const [rows, fileName] = write.calls.mostRecent().args as unknown as [(string | number)[][], string];
        expect(rows.length).toBe(5);   // the header and all four rows (the page shows two)
        expect(rows.slice(1).map(r => r[1])).toEqual(w4().all.items.map(i => i.actionId));
        expect(fileName).toMatch(/^Office actions .*\.xlsx$/);
      });

      it('the Board loads every row and is read-only: a column per status, links only', () => {
        const { f } = create('office.actions-tracker', w4().trackerBoard, { ref: REF });
        const req = one();
        expect([params(req)['pageSize'], params(req)['sortBy']]).toEqual(['100', 'due']);
        req.flush({ success: true, data: w4().all });
        f.detectChanges();
        expect(all(f, '.trk-col__title').map(words)).toEqual(['To Do 1', 'In Progress 1', 'In Review 0', 'Overdue 1', 'Done 1',
          'Deferred 0', 'Cancelled 0']);
        const board = el(f).querySelector('.trk-board')!;
        expect(board.querySelectorAll('button, select, input, [draggable="true"]').length).toBe(0);
        expect(board.querySelectorAll('a').length).toBe(4);
        expect(words(el(f).querySelector('.trk-hint'))).toBe('Read-only: a status changes on the action\'s own page.');
      });

      it('By owner lists a shared action under each owner, the unassigned last', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        buttonByText(f, 'By owner').click();
        f.detectChanges();
        const req = one();
        expect(params(req)['pageSize']).toBe('100');
        req.flush({ success: true, data: w4().all });
        f.detectChanges();
        expect(all(f, '.trk-owner__name').map(words)).toEqual(['Mariam <Al Ali> 2 · 2 open', 'Sara Khan 2 · 2 open', 'Unassigned 1 · 0 open']);
        expect(buttonByText(f, 'By owner').getAttribute('aria-pressed')).toBe('true');
        expect(words(el(f).querySelector('.trk-hint'))).toBe('A shared action is listed under each of its owners.');
      });

      it('a failed list says why, with Try again, and nothing else changes', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ message: 'The office is not available.' }, { status: 403, statusText: 'Forbidden' });
        f.detectChanges();
        expect(text(f)).toContain('The office is not available.');
        buttonByText(f, 'Try again').click();
        f.detectChanges();
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        expect(all(f, 'tbody tr').length).toBe(2);
      });

      it('New action and Export to Excel sit in the panel\'s header when the settings show them', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        const header = el(f).querySelector('.dp__actions')!;
        expect(header.querySelector('app-new-action-button')).toBeTruthy();
        expect(words(header.querySelector('button'))).toBe('Export to Excel');
        expect(el(f).querySelector('.dp__body app-new-action-button, .dp__body [panelActions]')).toBeNull();

        const off = create('office.actions-tracker', w4().trackerBoard, { ref: REF });
        one().flush({ success: true, data: w4().all });
        off.f.detectChanges();
        expect(el(off.f).querySelector('app-new-action-button')).toBeNull();
        expect(all(off.f, 'button').some(b => words(b) === 'Export to Excel')).toBeFalse();
      });

      it('the foot says how many and who the office is (AM-2)', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        one().flush({ success: true, data: w4().page1 });
        f.detectChanges();
        expect(all(f, 'app-dash-panel .panel-foot span').map(words)).toEqual(['4 office actions', OFFICE_CREATORS_NOTE]);
        expect(text(f)).toContain('4 office actions · 3 open · 1 overdue');
      });

      it('lists nothing and shows only the sentence when the office is not ready', () => {
        const { f } = create('office.actions-tracker', w4().trackerChoose, { ref: REF });
        expect(items().length).toBe(0);
        expect(text(f)).toContain(w4().trackerChoose.message!);
        expect(el(f).querySelector('.trk-bar')).toBeNull();
      });
    });

    describe('outside a dashboard page (the builder\'s preview)', () => {
      beforeEach(() => {
        setUp();
        http = TestBed.inject(HttpTestingController);
      });
      afterEach(() => http.verify());

      it('lists nothing and offers neither New action nor Export', () => {
        const { f } = create('office.actions-tracker', w4().tracker, { ref: REF });
        expect(items().length).toBe(0);
        expect(text(f)).toContain('The office actions are listed on the dashboard.');
        expect(el(f).querySelector('app-new-action-button')).toBeNull();
        expect(all(f, 'button').some(b => words(b) === 'Export to Excel')).toBeFalse();
      });
    });
  });

  it('no W-4 widget is ever "empty": each speaks for itself', () => {
    const data = w4();
    for (const [key, d] of [['office.actions-stats', data.stats], ['office.actions-tracker', data.tracker],
      ['office.actions-by-owner', data.byOwnerNone], ['office.actions-by-source', data.bySource],
      ['office.actions-closed-per-week', data.closedPerWeek]] as [WidgetKey, unknown][]) {
      expect(isWidgetEmpty(key, d)).withContext(key).toBeFalse();
    }
    expect(WIDGET_REGISTRY.get('office.actions-stats')!.statRow).toBeTrue();
    expect(WIDGET_REGISTRY.get('office.actions-tracker')!.statRow).toBeFalse();
  });
});
