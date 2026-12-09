import { ComponentFixture, TestBed } from '@angular/core/testing';
import { computed } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { WidgetKey, WidgetRef, WidgetState } from '../../../../models/dashboard-widget.model';
import { ActionDrill, DashboardDrill, RowDrill, WidgetDrill } from '../../shared/drilldown.model';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WIDGET_REGISTRY } from '../widget-registry';
import { isWidgetEmpty } from '../widget-empty';
import { barGeometry, barStyle, headerTicks, todayPosition } from '../../../projects/components/project-gantt/gantt-layout.util';
import { toDayNumber } from '../../../../shared/utils/work-calendar.util';
import { w2 } from '../../../../shared/testing/w2-fixtures';
import { clipped, forecastBars, monthScale, projectTableSheet, signedDays, splitTickLabel } from './department-view-parts';
import { PortfolioProjectTableWidgetComponent } from './portfolio-project-table-widget.component';

// WO-2026-12 W-2: the department view widgets draw the server's rows in the server's order; "Actions done / plan" is
// Actions done against the planned % and Completion only a column of its own (AM-11); the chart's geometry is the project
// Gantt's; every row and number leads to exactly its records; texts are text only.

type AnyWidget = DashboardWidget<unknown>;
const OFFICE = 'a2000000-0000-4000-8000-000000000001';
const D1 = 'a2000000-0000-4000-8000-0000000000d1';
const P1 = 'a2000000-0000-4000-8000-0000000000b1';
const REF: WidgetRef = { dashboardId: 'dash-1', widgetId: 'wid-1' } as WidgetRef;

function setUp(navigator?: object) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
      ...(navigator ? [{ provide: DashboardNavigator, useValue: navigator }] : []),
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

describe('Department view widgets (WO-2026-12 W-2)', () => {
  // ── portfolio.project-table ────────────────────────────────────────────────

  describe('portfolio.project-table', () => {
    beforeEach(() => setUp());

    it('draws code and name, then the columns chosen in the order chosen', () => {
      const { f } = create('portfolio.project-table', w2().table);
      expect(all(f, 'thead th').map(words)).toEqual([
        'Project', 'Type', 'RAG', 'Project manager', 'Actions done / plan', 'Next milestone', 'Planned end', 'Variance (WD)',
        'Open actions', 'Last update',
      ]);
      const first = all(f, 'tbody tr')[0];
      expect(words(first.querySelector('th .row-btn'))).toBe('ERP <upgrade> & cut-over');
      expect(words(first.querySelector('th small'))).toBe('PRJ-2026-081');
      expect(first.querySelector('app-rag-badge')!.textContent).toContain('Red');
    });

    it('AM-11: "Actions done / plan" is Actions done against the planned %; Completion only as a column of its own', () => {
      const { f } = create('portfolio.project-table', w2().table);
      const cell = all(f, 'tbody tr')[0].querySelectorAll('td')[3];
      expect(words(cell.querySelector('[aria-hidden="true"]'))).toBe('30% / 55%');
      expect(words(cell.querySelector('.visually-hidden'))).toBe('Actions done 30% · plan 55%');
      expect(text(f)).not.toContain('Completion');

      const withAll = create('portfolio.project-table', w2().tableAllColumns).f;
      const headers = all(withAll, 'thead th').map(words);
      expect(headers).toContain('Completion');
      expect(headers.indexOf('Completion')).toBe(headers.indexOf('Actions done / plan') + 1);
      const erp = all(withAll, 'tbody tr').find(r => words(r.querySelector('th')).startsWith('ERP'))!;
      expect(words(erp.querySelectorAll('td')[headers.indexOf('Completion') - 1])).toBe('Completion 62.5%');
    });

    it('a project without a baseline shows a dash for plan and variance, with the words', () => {
      const { f } = create('portfolio.project-table', w2().table, {});
      (f.componentInstance as unknown as PortfolioProjectTableWidgetComponent).go(1);
      f.detectChanges();
      const move = all(f, 'tbody tr:not(.off-page)')[0];
      expect(words(move.querySelector('th'))).toContain('Office move');
      const cells = move.querySelectorAll('td');
      expect(words(cells[3].querySelector('[aria-hidden="true"]'))).toBe('20% / —');
      expect(words(cells[3].querySelector('.visually-hidden'))).toBe('Actions done 20% · no baseline');
      expect(words(cells[6].querySelector('[aria-hidden="true"]'))).toBe('—');
      expect(words(cells[6].querySelector('.visually-hidden'))).toBe('No baseline');
    });

    it('pages through every row of the server, in its order', () => {
      const { f } = create('portfolio.project-table', w2().table);
      const names = () => all(f, 'tbody tr:not(.off-page) th .row-btn').map(words);
      expect(names()).toEqual(['ERP <upgrade> & cut-over', 'Campus Wi-Fi refresh', 'Budget planning tool']);
      expect(words(el(f).querySelector('.pager__where'))).toBe('Rows 1–3 of 4');
      expect(buttonByText(f, 'Previous').getAttribute('aria-disabled')).toBe('true');
      buttonByText(f, 'Next').click();
      f.detectChanges();
      expect(names()).toEqual(['Office move']);
      expect(words(el(f).querySelector('.pager__where'))).toBe('Rows 4–4 of 4');
      expect(buttonByText(f, 'Next').getAttribute('aria-disabled')).toBe('true');   // still focusable: the focus stays
      expect(buttonByText(f, 'Previous').getAttribute('aria-disabled')).toBe('false');
      buttonByText(f, 'Next').click();   // past the last page: nothing changes
      f.detectChanges();
      expect(names()).toEqual(['Office move']);
      expect(words(el(f).querySelector('caption'))).toContain('rows 4 to 4 of 4');
      // Every row stays in the table for print; the other pages' are hidden on screen.
      expect(all(f, 'tbody th .row-btn').map(words)).toEqual(['ERP <upgrade> & cut-over', 'Campus Wi-Fi refresh', 'Budget planning tool', 'Office move']);
      expect(all(f, 'tbody tr.off-page').every(r => getComputedStyle(r).display === 'none')).toBeTrue();
      expect(all(f, 'tbody tr.off-page').length).toBe(3);
    });

    it('a refresh with fewer rows keeps the page inside them', () => {
      const { f } = create('portfolio.project-table', w2().table);
      buttonByText(f, 'Next').click();
      f.detectChanges();
      const fewer = w2().table;
      fewer.rows = fewer.rows.slice(0, 2);
      fewer.total = 2;
      f.componentRef.setInput('state', { data: fewer, loading: false, failed: false });
      f.detectChanges();
      expect(all(f, 'tbody tr:not(.off-page) th .row-btn').length).toBe(2);
      expect(el(f).querySelector('.pager')).toBeNull();
    });

    it('a project opens the project target; its open and overdue actions list its items', () => {
      const { f, drills } = create('portfolio.project-table', w2().table, { ref: REF });
      (all(f, 'tbody th .row-btn')[0] as HTMLButtonElement).click();
      expect(last(drills)).toEqual(jasmine.objectContaining({ kind: 'dashboard', target: 'project', projectId: P1, departmentId: D1 }));
      expect((last(drills) as DashboardDrill & { widget?: WidgetRef }).widget).toEqual(REF);

      const open = el(f).querySelector(`[aria-label="5 open actions of ERP <upgrade> & cut-over"]`) as HTMLButtonElement;
      open.click();
      const openDrill = last(drills) as ActionDrill;
      expect(openDrill.kind).toBe('actions');
      expect(openDrill.filter).toEqual({ projectId: P1, openOnly: true });
      const overdue = el(f).querySelector(`[aria-label="2 overdue of ERP <upgrade> & cut-over"]`) as HTMLButtonElement;
      overdue.click();
      expect((last(drills) as ActionDrill).filter).toEqual({ projectId: P1, overdueOnly: true });
      expect(drills.length).toBe(3);   // a number's click does not also open the row
    });

    it('marks a stale update and a project never updated', () => {
      const { f } = create('portfolio.project-table', w2().table);
      const wifi = all(f, 'tbody tr')[1];
      expect(words(wifi.querySelectorAll('td')[8])).toBe('Never Stale');
      expect(words(all(f, 'tbody tr')[0].querySelectorAll('td')[8])).toBe('Dec 1, 2026');
    });

    it('a project not yet started has no RAG badge but the words', () => {
      const { f } = create('portfolio.project-table', w2().tableAllColumns);
      const draft = all(f, 'tbody tr').find(r => words(r.querySelector('th')).startsWith('Records archive'))!;
      expect(draft.querySelector('app-rag-badge')).toBeNull();
      expect(draft.textContent).toContain('Not started');
    });

    it('the export takes every row (not only the page) with the columns shown', () => {
      const sheet = projectTableSheet(w2().table);
      expect(sheet.rows[0]).toEqual([
        'Code', 'Project', 'Type', 'RAG', 'Project manager', 'Actions done %', 'Plan %', 'Next milestone', 'Next milestone due',
        'Planned end', 'Variance (working days)', 'Open actions', 'Overdue actions', 'Last update', 'Stale',
      ]);
      expect(sheet.rows.length).toBe(5);
      expect(sheet.rows[1]).toEqual([
        'PRJ-2026-081', 'ERP <upgrade> & cut-over', 'Strategic', 'Red', 'Mariam Al Ali', 30, 55, 'Data migration signed off',
        '2026-12-18', '2027-03-31', 22, 5, 2, '2026-12-01', 'No',
      ]);
      expect(sheet.rows[4].slice(5, 7)).toEqual([20, '']);
      const lastCol = sheet.rows[0].indexOf('Last update'), staleCol = sheet.rows[0].indexOf('Stale');
      expect(sheet.rows.slice(1).map(r => [r[0], r[lastCol], r[staleCol]])).toEqual([
        ['PRJ-2026-081', '2026-12-01', 'No'], ['PRJ-2026-082', 'Never', 'Yes'],
        ['PRJ-2026-083', '2026-12-07', 'No'], ['PRJ-2026-084', '2026-11-20', 'Yes'],
      ]);
      expect(sheet.fileName).toBe('Projects Office of the President 2026-12-09.xlsx');

      const allColumns = projectTableSheet(w2().tableAllColumns);
      expect(allColumns.rows[0]).toContain('Completion %');
      expect(allColumns.rows.find(r => r[0] === 'PRJ-2026-085')![allColumns.rows[0].indexOf('RAG')]).toBe('Not started');
    });

    it('not Ready: the sentence only — no table, no export', () => {
      const { f } = create('portfolio.project-table', w2().tableChoose);
      expect(words(el(f).querySelector('app-portfolio-message'))).toBe('Choose a workspace to see its figures.');
      expect(el(f).querySelector('table')).toBeNull();
      expect(text(f)).not.toContain('Export');
    });

    it('a Ready office without a project offers no export', () => {
      const { f } = create('portfolio.project-table', { ...w2().table, rows: [], total: 0 });
      expect(text(f)).not.toContain('Export');
    });

    it('a Ready office without a project is the portfolio group\'s empty state', () => {
      expect(isWidgetEmpty('portfolio.project-table', { ...w2().table, rows: [], total: 0 })).toBeTrue();
      expect(isWidgetEmpty('portfolio.project-table', w2().table)).toBeFalse();
      expect(isWidgetEmpty('portfolio.project-table', w2().tableChoose)).toBeFalse();
    });
  });

  // ── portfolio.baseline-vs-forecast ────────────────────────────────────────

  describe('portfolio.baseline-vs-forecast', () => {
    beforeEach(() => setUp());

    it('the scale is exactly the server\'s months, on the Gantt\'s day numbers', () => {
      const s = monthScale('2026-11-01', '2027-07-31');
      expect(s.startDay).toBe(toDayNumber('2026-11-01'));
      expect(s.endDay).toBe(toDayNumber('2027-07-31'));
      expect(s.days).toBe(273);
      const ticks = headerTicks(s);
      expect(ticks.top.map(t => t.label)).toEqual(['Q4 2026', 'Q1 2027', 'Q2 2027', 'Q3 2027']);
      expect(ticks.bottom.map(t => t.label)).toEqual(['Nov', 'Dec', 'Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul']);
    });

    it('draws the header, a row per project and the today line where the Gantt puts them', () => {
      const data = w2().chart;
      const { f } = create('portfolio.baseline-vs-forecast', data);
      expect(all(f, '.bvf__band--months .bvf__tick').map(words)).toEqual(['Nov', 'Dec', 'Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul']);
      expect(all(f, '.bvf__tick--split').map(t => [...t.children].map(words)))
        .toEqual([['Q4', '2026'], ['Q1', '2027'], ['Q2', '2027'], ['Q3', '2027']]);
      expect(splitTickLabel('Jul')).toEqual({ head: 'Jul', tail: '' });
      expect(all(f, '.bvf__row').length).toBe(4);
      const scale = monthScale(data.rangeFrom, data.rangeTo);
      const today = el(f).querySelector('.bvf__today') as HTMLElement;
      expect(parseFloat(today.style.left)).toBeCloseTo(todayPosition(scale, '2026-12-09')!, 3);
    });

    it('each bar is the Gantt\'s barGeometry, cut to the months; the part past the baseline starts the day after it', () => {
      const data = w2().chart;
      const { f } = create('portfolio.baseline-vs-forecast', data);
      const scale = monthScale(data.rangeFrom, data.rangeTo);
      const erp = all(f, '.bvf__row')[0];
      const drawn = (sel: string) => {
        const st = (erp.querySelector(sel) as HTMLElement).style;
        return [parseFloat(st.left), parseFloat(st.width)];
      };
      const expected = (start: string, end: string) => {
        const st = barStyle(clipped(barGeometry(scale, start, end)));
        return [parseFloat(st['left']), parseFloat(st['width'])];
      };
      const close = (a: number[], b: number[]) => a.forEach((x, i) => expect(x).toBeCloseTo(b[i], 3));
      close(drawn('.bvf__bar--forecast'), expected('2026-06-01', '2027-03-31'));
      expect(drawn('.bvf__bar--forecast')[0]).toBe(0);   // cut at the first month
      close(drawn('.bvf__bar--baseline'), expected('2026-06-01', '2027-02-26'));
      close(drawn('.bvf__bar--past'), expected('2027-02-27', '2027-03-31'));
      expect(drawn('.bvf__bar--past')[0]).toBeGreaterThan(0);
      expect(erp.querySelector('.bvf__bar--forecast')!.classList).toContain('cut-start');   // starts before November
      expect(forecastBars(scale, data.rows[2]).past).toBeNull();   // on its baseline
    });

    it('a bar is cut to the months, none when no day is inside; a forecast running on past them is marked', () => {
      expect(clipped({ left: -10, width: 30 })).toEqual({ left: 0, width: 20 });
      expect(clipped({ left: 90, width: 30 })).toEqual({ left: 90, width: 10 });
      expect(clipped({ left: -10, width: 10 })).toBeNull();   // ends where the months start
      expect(clipped({ left: 100, width: 5 })).toBeNull();    // starts where they end
      expect(clipped(null)).toBeNull();

      const data = w2().chart;
      const scale = monthScale(data.rangeFrom, data.rangeTo);
      const later = { ...data.rows[3], plannedEndDate: '2027-09-30T00:00:00.000Z' };
      expect([forecastBars(scale, data.rows[3]).forecastCutEnd, forecastBars(scale, later).forecastCutEnd]).toEqual([false, true]);
      const { f } = create('portfolio.baseline-vs-forecast', { ...data, rows: [later] });
      const bar = all(f, '.bvf__row')[0].querySelector('.bvf__bar--forecast')!;
      expect(bar.classList).toContain('cut-end');
      expect(bar.classList).not.toContain('cut-start');
    });

    it('a project without a baseline says so in words and has no baseline bar', () => {
      const { f } = create('portfolio.baseline-vs-forecast', w2().chart);
      const move = all(f, '.bvf__row')[3];
      expect(words(move.querySelector('.bvf__name .row-btn'))).toBe('Office move');
      expect(words(move.querySelector('.bvf__none'))).toBe('No baseline');
      expect(move.querySelector('.bvf__bar--baseline')).toBeNull();
      expect(words(move.querySelector('.visually-hidden'))).toBe('No baseline; forecast 1 Dec 2026 to 31 May 2027.');
    });

    it('each row is said in words for a screen reader; the bars are hidden from it', () => {
      const { f } = create('portfolio.baseline-vs-forecast', w2().chart);
      const erp = all(f, '.bvf__row')[0];
      expect(words(erp.querySelector('.visually-hidden'))).toBe(
        'Baseline 1 Jun 2026 to 26 Feb 2027; forecast 1 Jun 2026 to 31 Mar 2027, past the baseline; 22 working days behind.');
      expect(erp.querySelector('.bvf__track')!.getAttribute('aria-hidden')).toBe('true');
    });

    it('bars outside the months are said, not drawn', () => {
      const { f } = create('portfolio.baseline-vs-forecast', w2().chartOutside);
      const row = all(f, '.bvf__row')[0];
      expect(row.querySelector('.bvf__bar--forecast')).toBeNull();
      expect(row.querySelector('.bvf__bar--baseline')).toBeNull();
      expect(words(row.querySelector('.bvf__none--right'))).toBe('Outside these months');
    });

    it('counts past and without a baseline; "View all N" lists every project counted, in the server\'s order', () => {
      const { f, drills } = create('portfolio.baseline-vs-forecast', w2().chart);
      expect(words(el(f).querySelector('.panel-foot'))).toBe('2 projects past their baseline · 1 without a baseline');
      buttonByText(f, 'View all 5').click();
      const list = last(drills) as RowDrill;
      expect(list.kind).toBe('rows');
      expect(list.rows.map(r => r.code)).toEqual(['PRJ-2026-081', 'PRJ-2026-082', 'PRJ-2026-083', 'PRJ-2026-084', 'PRJ-2026-086']);
      (all(f, '.bvf__name .row-btn')[1] as HTMLButtonElement).click();
      expect(last(drills)).toEqual(jasmine.objectContaining({ kind: 'dashboard', target: 'project', projectId: 'a2000000-0000-4000-8000-0000000000b2' }));
    });

    it('no "View all" when every project is drawn; none under way is the empty state', () => {
      const data = w2().chart;
      data.total = data.rows.length;
      data.projects = data.projects.slice(0, 4);
      const { f } = create('portfolio.baseline-vs-forecast', data);
      expect(text(f)).not.toContain('View all');
      expect(isWidgetEmpty('portfolio.baseline-vs-forecast', w2().chartNone)).toBeTrue();
    });

    it('signed variance: behind +, ahead −, none a dash', () => {
      expect([signedDays(12), signedDays(-3), signedDays(0), signedDays(null)]).toEqual(['+12', '−3', '0', '—']);
    });
  });

  // ── office.actions-list ───────────────────────────────────────────────────

  describe('office.actions-list', () => {
    it('lists the most urgent first with owner (+N), planned end and status; a row opens the item', () => {
      setUp();
      const { f } = create('office.actions-list', w2().officeList);
      const rows = all(f, '.oal__row');
      expect(rows.length).toBe(3);
      const first = rows[0];
      const link = first.querySelector('a.oal__title') as HTMLAnchorElement;
      expect(words(link)).toBe('Sign the <vendor> & data contract');   // text, never HTML
      expect(link.getAttribute('href')).toBe('/actions/a2000000-0000-4000-8000-0000000000e1/view');
      expect(words(first.querySelector('.oal__main'))).toContain('Owner: Mariam Al Ali +2 · Planned end Nov 30, 2026');
      expect(words(first.querySelector('.oal__late'))).toBe('9 days overdue');
      expect(first.querySelector('app-status-badge')).not.toBeNull();
      expect(words(rows[2].querySelector('.oal__main'))).toContain('Unassigned');
      expect(rows[2].querySelector('.oal__late')).toBeNull();
      expect(words(el(f).querySelector('.panel-foot'))).toBe('3 of 6 open · 2 overdue');
    });

    it('"View all N" lists the office\'s open actions when the dashboard has no tracker target', () => {
      setUp({ tracker: computed(() => null) });
      const { f, drills } = create('office.actions-list', w2().officeList, { ref: REF });
      const all6 = el(f).querySelector('[aria-label="View all 6 open office actions"]') as HTMLButtonElement;
      all6.click();
      const drill = last(drills) as ActionDrill & { widget?: WidgetRef };
      expect(drill.kind).toBe('actions');
      expect(drill.filter).toEqual({ createdByOfficeOf: OFFICE, openOnly: true });
      expect(drill.widget).toEqual(REF);
    });

    it('"View all N" opens the tracker target when the dashboard has one', () => {
      setUp({ tracker: computed(() => ({ id: 'T' })) });
      const { f, drills } = create('office.actions-list', w2().officeList);
      (el(f).querySelector('[aria-label="View all 6 open office actions in the tracker"]') as HTMLButtonElement).click();
      expect(last(drills)).toEqual(jasmine.objectContaining({ kind: 'dashboard', target: 'tracker' }));
    });

    it('none open: says so, no "View all"', () => {
      setUp();
      const { f } = create('office.actions-list', w2().officeListEmpty);
      expect(text(f)).toContain('The office has no open action.');
      expect(text(f)).not.toContain('View all');
    });
  });

  // ── The panel's header ─────────────────────────────────────────────────────
  it('puts "Export to Excel" and "View all N" in the header of the panel, not its body', () => {
    setUp({ tracker: computed(() => null) });
    const cases: [WidgetKey, unknown, string][] = [
      ['portfolio.project-table', w2().table, 'Export to Excel'],
      ['portfolio.baseline-vs-forecast', w2().chart, 'View all 5'],
      ['office.actions-list', w2().officeList, 'View all 6'],
    ];
    for (const [key, data, label] of cases) {
      const { f } = create(key, data);
      const button = buttonByText(f, label);
      expect(button).withContext(key).toBeTruthy();
      expect(button.closest('.dp__actions')).withContext(key).not.toBeNull();
      expect(button.closest('.dp__body')).withContext(key).toBeNull();
    }
  });
});
