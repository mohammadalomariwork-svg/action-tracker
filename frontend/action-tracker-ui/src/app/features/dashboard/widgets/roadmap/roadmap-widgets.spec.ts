import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { WidgetKey, WidgetRef, WidgetState } from '../../../../models/dashboard-widget.model';
import { RoadmapFinding } from '../../../../models/roadmap-widget.model';
import { DashboardDrill, RowDrill, WidgetDrill } from '../../shared/drilldown.model';
import { DashboardWidget } from '../dashboard-widget';
import { WIDGET_REGISTRY } from '../widget-registry';
import { emptyGroups, isWidgetEmpty } from '../widget-empty';
import { barGeometry, headerTicks } from '../../../projects/components/project-gantt/gantt-layout.util';
import { w5 } from '../../../../shared/testing/w5-fixtures';
import { monthScale } from '../department/department-view-parts';
import {
  dependencyWords, findingText, roadmapBar, roadmapPeriodBands, roadmapScale, roadmapTicks, trackMinWidth,
} from './roadmap-parts';

// WO-2026-12 W-5: the roadmap widgets draw the server's rows, groups, dependencies, periods and findings; the bars are the
// project Gantt's geometry, filled to Actions done (AM-11) and never draggable; every number lists exactly its records;
// the watch-list's sentences are composed here from structured findings; texts are text only.

type AnyWidget = DashboardWidget<unknown>;
const D1 = 'a5000000-0000-4000-8000-0000000000d1';
const P1 = 'a5000000-0000-4000-8000-0000000000b1';
const P4 = 'a5000000-0000-4000-8000-0000000000b4';
const REF: WidgetRef = { dashboardId: 'dash-1', widgetId: 'wid-5' };

function setUp() {
  TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
}

function create(key: WidgetKey, data: unknown, opts: { ref?: WidgetRef } = {})
  : { f: ComponentFixture<AnyWidget>; drills: WidgetDrill[] } {
  const f = TestBed.createComponent(WIDGET_REGISTRY.get(key)!.component) as ComponentFixture<AnyWidget>;
  f.componentRef.setInput('state', { data, loading: false, failed: false } as WidgetState<unknown>);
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
const last = <T>(xs: T[]) => xs[xs.length - 1];
/** After layout: the arrows' rows are measured in an afterNextRender, then drawn. */
async function settle(f: ComponentFixture<unknown>): Promise<void> {
  f.detectChanges();
  await f.whenStable();
  f.detectChanges();
}

describe('Roadmap widgets (WO-2026-12 W-5)', () => {
  // ── roadmap-parts: the project Gantt's geometry ──────────────────────────────

  describe('roadmap-parts', () => {
    const g = w5().gantt;

    it('the quarter zoom is W-2\'s month scale; the month zoom the Gantt\'s months over weeks; the year zoom years over quarters', () => {
      expect(roadmapScale('quarter', g.rangeFrom, g.rangeTo)).toEqual(monthScale(g.rangeFrom, g.rangeTo));
      const month = roadmapScale('month', g.rangeFrom, g.rangeTo);
      expect(month.zoom).toBe('month');
      expect(roadmapTicks('month', month)).toEqual(headerTicks(month));
      const year = roadmapScale('year', g.rangeFrom, g.rangeTo);
      const ticks = roadmapTicks('year', year);
      expect(ticks.top.map(t => t.label)).toEqual(['2026', '2027']);
      expect(ticks.bottom.map(t => t.label)).toEqual(['Q4', 'Q1', 'Q2', 'Q3', 'Q4']);
      const quarters = headerTicks(year).top;
      expect(ticks.top[1].left).toBeCloseTo(quarters[1].left, 6);
      expect(ticks.top[1].width).toBeCloseTo(quarters.slice(1).reduce((s, q) => s + q.width, 0), 6);
      expect(ticks.top[0].width + ticks.top[1].width).toBeCloseTo(100, 6);
    });

    it('scrolls sideways below the zoom\'s width; the year zoom always fits', () => {
      const s = roadmapScale('quarter', g.rangeFrom, g.rangeTo);
      expect(trackMinWidth('month', s)).toBeGreaterThan(trackMinWidth('quarter', s));
      expect(trackMinWidth('month', s)).toBe(s.days * 4);   // about 120 px a month
      expect(trackMinWidth('quarter', s)).toBe(Math.round(s.days * 1.5));   // about 45 px a month
      expect(trackMinWidth('quarter', s)).toBeGreaterThan(0);
      expect(trackMinWidth('year', s)).toBe(0);
    });

    it('AM-11: the bar is the Gantt\'s barGeometry of the planned dates, filled to Actions done of its whole length', () => {
      const s = roadmapScale('quarter', g.rangeFrom, g.rangeTo);
      const row = g.groups[0].rows.find(r => r.project.code === 'PRJ-2026-086')!;   // Identity platform, inside the months
      const raw = barGeometry(s, row.plannedStartDate, row.plannedEndDate)!;
      const bar = roadmapBar(s, row);
      expect(bar.bar).toEqual(raw);
      expect(bar.fill!.left).toBeCloseTo(raw.left, 6);
      expect(bar.fill!.width).toBeCloseTo(raw.width * 0.55, 6);
      expect(bar.cutStart).toBeFalse();

      // The ERP starts before the months drawn: cut at the start, the fill measured on the whole bar, then cut too.
      const erp = roadmapBar(s, g.groups[0].rows[0]);
      const erpRaw = barGeometry(s, g.groups[0].rows[0].plannedStartDate, g.groups[0].rows[0].plannedEndDate)!;
      expect(erp.cutStart).toBeTrue();
      expect(erp.cutEnd).toBeFalse();
      expect(erp.bar!.left).toBe(0);
      // The Office move ends after the months drawn: cut at the end only.
      const move = roadmapBar(s, g.groups[2].rows[0]);
      expect(move.cutStart).toBeFalse();
      expect(move.cutEnd).toBeTrue();
      expect(bar.cutEnd).toBeFalse();
      expect(erp.fill!.width).toBeCloseTo(erpRaw.left + erpRaw.width * 0.3, 6);
      expect(erp.marks.map(m => m.mark.code)).toEqual(['MS-002', 'MS-003']);
      const due = barGeometry(s, '2027-03-15', '2027-03-15')!;
      expect(erp.marks[1].left).toBeCloseTo(due.left + due.width / 2, 6);
      expect(erp.marks[1].title).toBe('Gate MS-003 Go-live gate, due 15 Mar 2027 · On track');

      // No Actions done: no fill.
      const archive = g.groups[1].rows[1];
      expect(roadmapBar(s, archive).fill).toBeNull();
      expect(roadmapBar(s, archive).bar).toBeNull();   // wholly after the months drawn
    });

    it('a period band per period with its kind', () => {
      const s = roadmapScale('quarter', g.rangeFrom, g.rangeTo);
      const bands = roadmapPeriodBands(s, g.periods);
      expect(bands.map(b => [b.name, b.kind])).toEqual([['Year-end freeze', 'freeze'], ['Ramadan hours', 'information']]);
      expect(bands[0].title).toBe('Freeze period Year-end freeze: Sun 20 Dec 2026 – Sun 3 Jan 2027');
      expect(bands[1].title).toMatch(/^Information period Ramadan hours: /);
    });

    it('a dependency in words from each end, with the slack in the shared wording', () => {
      const conflict = g.dependencies[1];
      expect(dependencyWords(P4, conflict))
        .toBe('Needs PRJ-2026-081 ERP <upgrade> & cut-over (finishes 31 Mar 2027): Conflict: overlaps by 63 working days');
      expect(dependencyWords(P1, conflict))
        .toBe('Needed by PRJ-2026-084 Office move (starts 4 Jan 2027): Conflict: overlaps by 63 working days');
      expect(dependencyWords(P1, g.dependencies[2]))
        .toBe('PRJ-2026-081 MS-003 Go-live gate needs PRJ-2026-081 MS-002 Data migrated (finishes 20 Jan 2027): 27 working days of slack');
    });

    it('composes each rule\'s sentence from the structured finding', () => {
      const w = w5().watch;
      expect(w.findings.map(f => findingText(f, w.officeTitle))).toEqual([
        'PRJ-2026-083 Budget planning tool: MS-006 Vendor selected is due 29 Dec 2026, inside the freeze period Year-end freeze (20 Dec 2026 – 3 Jan 2027).',
        'PRJ-2026-084 Office move starts 4 Jan 2027 and needs PRJ-2026-081 ERP <upgrade> & cut-over to finish first (31 Mar 2027) — conflict: overlaps by 63 working days.',
        'Digital Services: 2 active projects planned under way in Q4 2026, more than 1 — PRJ-2026-081 ERP <upgrade> & cut-over and PRJ-2026-086 Identity platform.',
        'Finance: 2 gates due within two weeks, 29 Dec 2026 – 11 Jan 2027, across PRJ-2026-083 Budget planning tool.',
        'Digital Services: 2 gates and key milestones due in January 2027, above the load threshold of 1.',
        'Finance: 2 gates and key milestones due in January 2027, above the load threshold of 1.',
      ]);
    });

    it('a tight dependency without a conflict, a peak before a freeze and a finding without a department', () => {
      const w = w5().watch;
      const tight: RoadmapFinding = {
        ...w.findings[1], severity: 'watch',
        dependency: { ...w.findings[1].dependency!, slackWorkingDays: 2, isConflict: false },
      };
      expect(findingText(tight)).toContain('to finish first (31 Mar 2027) — only 2 working days of slack (fewer than 5 working days).');
      const none: RoadmapFinding = { ...tight, dependency: { ...tight.dependency!, slackWorkingDays: 0 } };
      expect(findingText(none)).toContain('— no slack (fewer than 5 working days).');
      const peak: RoadmapFinding = { ...w.findings[4], period: w5().gantt.periods[0], departmentName: null };
      expect(findingText(peak, 'Office of the President'))
        .toBe('Office of the President: 2 gates and key milestones due in January 2027, above the load threshold of 1, just before the freeze period Year-end freeze (from 20 Dec 2026).');
      // A quarter is named from any of its days, not only its first.
      for (const [from, quarter] of [['2026-12-15', 'Q4 2026'], ['2027-03-31', 'Q1 2027'], ['2027-06-01', 'Q2 2027'], ['2027-09-30', 'Q3 2027']]) {
        expect(findingText({ ...w.findings[2], from })).withContext(from).toContain(`planned under way in ${quarter}, more than 1`);
      }
    });
  });

  // ── roadmap.gantt ────────────────────────────────────────────────────────────

  describe('roadmap.gantt', () => {
    beforeEach(() => setUp());

    it('groups the rows under collapsible headers "N projects" with G / A / R, rows in the server\'s order', () => {
      const { f } = create('roadmap.gantt', w5().gantt);
      const heads = all(f, '.rm__group-head button');
      expect(heads.map(words)).toEqual([
        'Digital Services, 3 projects, 1 green, 1 amber, 1 red1G1A1R', 'Finance, 2 projects, 1 green, 1 amber, 0 red1G1A0R',
        'Office of the President, 1 project, 1 green, 0 amber, 0 red1G0A0R',
      ]);
      expect(heads.map(h => [...h.querySelectorAll('.rm__mix-n')].map(words).join(' '))).toEqual(['1G 1A 1R', '1G 1A 0R', '1G 0A 0R']);
      expect(all(f, '.rm__row .row-btn').map(words)).toEqual([
        'ERP <upgrade> & cut-over', 'Campus Wi-Fi refresh', 'Identity platform', 'Budget planning tool', 'Records archive', 'Office move',
      ]);
      expect(el(f).querySelector('upgrade')).toBeNull();   // a name is text, never markup
      expect(heads[0].getAttribute('aria-expanded')).toBe('true');

      heads[0].click();
      f.detectChanges();
      expect(heads[0].getAttribute('aria-expanded')).toBe('false');
      expect(all(f, '.rm__row').length).toBe(3);
      expect(el(f).querySelector('#' + heads[0].getAttribute('aria-controls'))).toBeNull();
      heads[0].click();
      f.detectChanges();
      expect(all(f, '.rm__row').length).toBe(6);
    });

    it('each row: code, RAG word, S / O and Actions done; the bar filled to Actions done in the RAG\'s colour; On Hold dashed', () => {
      const { f } = create('roadmap.gantt', w5().gantt);
      const rows = all(f, '.rm__row');
      expect(words(rows[0].querySelector('.rm__name small'))).toBe('PRJ-2026-081 · Red · S · 30% done');
      expect(rows[0].querySelector('.rm__bar')!.className).toContain('rm__bar--red');
      expect(rows[0].querySelector('.rm__fill')!.className).toContain('rm__fill--red');
      expect(rows[1].querySelector('.rm__bar')!.classList).toContain('is-hold');
      expect(rows[1].querySelector('.rm__bar')!.classList).toContain('rm__bar--amber');
      expect(rows[2].querySelector('.rm__bar')!.classList).toContain('rm__bar--green');
      expect(rows[4].querySelector('.rm__bar')).toBeNull();
      expect(words(rows[4].querySelector('.rm__none'))).toBe('Outside these months');
      expect(rows[4].querySelector('.rm__fill')).toBeNull();
    });

    it('marks the gates and key milestones; baseline lines; period bands per kind; today; the row in words', () => {
      const { f } = create('roadmap.gantt', w5().gantt);
      const rows = all(f, '.rm__row');
      expect(rows[0].querySelectorAll('.rm__mark').length).toBe(2);
      expect(rows[1].querySelector('.rm__mark--gate.rm__mark--key')).not.toBeNull();
      expect(rows[0].querySelector('.rm__baseline')).not.toBeNull();
      expect(last(rows).querySelector('.rm__baseline')).toBeNull();   // no baseline
      expect(rows[0].querySelectorAll('.rm__period--freeze').length).toBe(1);
      expect(rows[0].querySelectorAll('.rm__period:not(.rm__period--freeze)').length).toBe(1);
      expect(rows[0].querySelector('.rm__today')).not.toBeNull();
      expect(rows[0].querySelector('.rm__track')!.getAttribute('aria-hidden')).toBe('true');
      expect(words(rows[0].querySelector('.visually-hidden'))).toBe(
        'PRJ-2026-081 ERP <upgrade> & cut-over: Red, Active, Strategic; planned 1 Sep 2026 to 31 Mar 2027; Actions done 30%; '
        + 'baseline 1 Sep 2026 to 26 Feb 2027; 22 working days behind; key milestone MS-002 Data migrated due 20 Jan 2027; '
        + 'gate MS-003 Go-live gate due 15 Mar 2027; Needs PRJ-2026-083 MS-007 UAT sign-off (finishes 7 Jan 2027): 36 working days of slack; '
        + 'Needed by PRJ-2026-084 Office move (starts 4 Jan 2027): Conflict: overlaps by 63 working days; '
        + 'PRJ-2026-081 MS-003 Go-live gate needs PRJ-2026-081 MS-002 Data migrated (finishes 20 Jan 2027): 27 working days of slack.');
      expect(words(el(f).querySelector('.rm__periods')))
        .toBe('Freeze periods: Year-end freeze (20 Dec 2026 – 3 Jan 2027). Information periods: Ramadan hours (8 Feb 2027 – 9 Mar 2027).');
      expect(words(el(f).querySelector('.panel-foot'))).toBe('6 projects · 3 dependencies, 1 conflict');
    });

    it('arrows between two rows (a conflict dashed), measured after layout; none inside one project', async () => {
      const { f } = create('roadmap.gantt', w5().gantt);
      await settle(f);
      expect(all(f, '.rm__arrow').length).toBe(2);
      expect(all(f, '.rm__arrow--conflict').length).toBe(1);
      expect(el(f).querySelector('.rm__arrows')!.getAttribute('aria-hidden')).toBe('true');
    });

    it('a dependency the server does not send is neither drawn nor mentioned', async () => {
      const d = w5().gantt;
      d.dependencies = d.dependencies.filter(x => x.successor.projectId !== P4);
      const { f } = create('roadmap.gantt', d);
      await settle(f);
      expect(all(f, '.rm__arrow--conflict').length).toBe(0);
      expect(text(f)).not.toContain('Office move (starts');
      expect(words(el(f).querySelector('.panel-foot'))).toBe('6 projects · 2 dependencies');
    });

    it('every switch off, the year zoom and no grouping: no header, marks, baseline, periods or arrows', () => {
      const { f } = create('roadmap.gantt', w5().ganttPlain);
      expect(all(f, '.rm__group-head').length).toBe(0);
      expect(all(f, '.rm__row').length).toBe(6);
      expect(all(f, '.rm__mark, .rm__baseline, .rm__period, .rm__arrow').length).toBe(0);
      expect(all(f, '.rm__band .rm__tick').map(words).slice(0, 2)).toEqual(['2026', '2027']);
      expect(all(f, '.rm__legend li').map(words)).toEqual(['Planned, filled to Actions done', 'Today']);
      expect(el(f).querySelector('.rm__periods')).toBeNull();
      expect(words(el(f).querySelector('.panel-foot'))).toBe('6 projects');
      expect(words(el(f).querySelector('.rm__name small'))).toBe('PRJ-2026-081 · Red · S · 30% done');
    });

    it('the project name opens the project target (F-8); nothing on the chart is draggable (W-7)', () => {
      const { f, drills } = create('roadmap.gantt', w5().gantt, { ref: REF });
      all(f, '.rm__row .row-btn')[0].click();
      expect(drills.length).toBe(1);
      const drill = drills[0] as DashboardDrill;
      expect(drill.kind).toBe('dashboard');
      expect(drill.target).toBe('project');
      expect(drill.projectId).toBe(P1);
      expect(drill.departmentId).toBe(D1);
      expect(all(f, '[draggable="true"], .cdk-drag, [cdkdrag]').length).toBe(0);
      expect(all(f, '.rm__bar[tabindex], .rm__mark[tabindex]').length).toBe(0);
    });

    it('no project under way; the office to choose', () => {
      const none = create('roadmap.gantt', w5().ganttNone).f;
      expect(words(el(none).querySelector('.panel-empty'))).toBe('No project is under way.');
      expect(isWidgetEmpty('roadmap.gantt', w5().ganttNone)).toBeTrue();
      expect(isWidgetEmpty('roadmap.gantt', w5().gantt)).toBeFalse();
      const choose = create('roadmap.gantt', w5().ganttChoose).f;
      expect(text(choose)).toContain(w5().ganttChoose.message!);
      expect(all(choose, '.rm__row').length).toBe(0);
    });
  });

  // ── roadmap.load-by-month ───────────────────────────────────────────────────

  describe('roadmap.load-by-month', () => {
    beforeEach(() => setUp());

    it('per department and month, a peak marked by colour and the word, the months with a peak marked in the total', () => {
      const { f } = create('roadmap.load-by-month', w5().load);
      expect(all(f, 'thead th').map(words)).toEqual(['Department', 'Dec 2026', 'Jan 2027', 'Feb 2027', 'Mar 2027', 'Apr 2027', 'May 2027']);
      const rows = all(f, 'tbody tr');
      expect(rows.map(r => words(r.querySelector('th')))).toEqual(['Digital Services', 'Finance', 'Office of the President', 'Total']);
      const cells = (r: HTMLElement) => [...r.querySelectorAll('td')].map(td =>
        words(td.querySelector('button')) + (td.querySelector('.rl__peak') ? ' Peak' : ''));
      expect(cells(rows[0])).toEqual(['0', '2 Peak', '0', '1', '0', '0']);
      expect(cells(rows[1])).toEqual(['1', '2 Peak', '0', '0', '0', '0']);
      expect(cells(rows[3])).toEqual(['1', '4 Peak', '0', '1', '0', '0']);
      expect(all(f, '.rl__peak').every(p => p.getAttribute('aria-hidden') === 'true')).toBeTrue();   // the button says "a peak"
      expect(all(f, 'td.is-peak').length).toBe(3);
      expect(rows[0].querySelectorAll('td button')[1].getAttribute('aria-label'))
        .toBe('2 gates and key milestones, Digital Services, Jan 2027, a peak');
      expect(words(el(f).querySelector('.panel-foot'))).toBe('6 gates and key milestones in six months · threshold 1 · peaks in Jan 2027');
    });

    it('every figure lists exactly its milestones (a list equals its figure)', () => {
      const d = w5().load;
      const { f, drills } = create('roadmap.load-by-month', d);
      const buttons = all(f, 'tbody td button');
      const figures = [...d.rows.flatMap(r => r.cells.map(c => c.milestoneIds)), ...d.months.map(m => m.milestoneIds)];
      expect(buttons.length).toBe(figures.length);
      buttons.forEach((b, i) => {
        b.click();
        const drill = last(drills) as RowDrill;
        expect(drill.kind).withContext(`figure ${i}`).toBe('rows');
        expect(drill.rows.length).withContext(`figure ${i}`).toBe(Number(words(b)));
        expect(drill.rows.map(r => r.code).sort()).withContext(`figure ${i}`)
          .toEqual(d.milestones.filter(m => figures[i].includes(m.id)).map(m => m.code).sort());
      });
      const jan = drills[1] as RowDrill;
      expect(jan.title).toBe('Digital Services, Jan 2027');
      expect(jan.subtitle).toBe('2 gates and key milestones due, above the threshold of 1');
      expect(jan.rows.map(r => r.code)).toEqual(['MS-004', 'MS-002']);
    });

    it('all milestones and the system\'s threshold in the words; no project under way', () => {
      const d = { ...w5().load, allMilestones: true, usesSystemThreshold: true, threshold: 8 };
      const { f } = create('roadmap.load-by-month', d);
      expect(words(el(f).querySelector('.panel-foot'))).toContain('6 milestones in six months · threshold 8 (the system’s)');
      const none = create('roadmap.load-by-month', w5().loadNone).f;
      expect(words(el(none).querySelector('.panel-empty'))).toBe('No project is under way.');
      expect(isWidgetEmpty('roadmap.load-by-month', w5().loadNone)).toBeTrue();
    });

    it('no project under way: the load table alone says so for the portfolio group; with rows it is drawn', () => {
      const board = [{ id: 'load', widgetKey: 'roadmap.load-by-month' as WidgetKey }, { id: 'watch', widgetKey: 'roadmap.watch-list' as WidgetKey }];
      const none: Record<string, unknown> = { load: w5().loadNone, watch: w5().watchNone };
      expect([...emptyGroups(board, id => none[id]).entries()]).toEqual([['load', 'portfolio']]);
      const some: Record<string, unknown> = { load: w5().load, watch: w5().watch };
      expect(emptyGroups(board, id => some[id]).size).toBe(0);
    });
  });

  // ── roadmap.watch-list ──────────────────────────────────────────────────────

  describe('roadmap.watch-list', () => {
    beforeEach(() => setUp());

    it('the findings in the server\'s order, the severity in words, the sentence with the records as buttons', () => {
      const w = w5().watch;
      const { f } = create('roadmap.watch-list', w);
      const items = all(f, '.wl__item');
      expect(items.length).toBe(6);
      expect(items.map(i => words(i.querySelector('.wl__head')))).toEqual([
        'High: Gate in a freeze', 'High: Tight dependency', 'Watch: Department load', 'Watch: Gate cluster', 'Watch: Peak month', 'Watch: Peak month',
      ]);
      expect(items.map(i => words(i.querySelector('.wl__text')))).toEqual(w.findings.map(x => findingText(x, w.officeTitle)));
      expect([...items[1].querySelectorAll('button')].map(words)).toEqual(['PRJ-2026-084 Office move', 'PRJ-2026-081 ERP <upgrade> & cut-over']);
      expect(el(f).querySelector('upgrade')).toBeNull();
      expect(words(el(f).querySelector('.panel-foot'))).toBe('6 of 7 findings shown, the most urgent first');
    });

    it('a project opens the project target; the milestones their list', () => {
      const w = w5().watch;
      const { f, drills } = create('roadmap.watch-list', w, { ref: REF });
      const first = all(f, '.wl__item')[0].querySelectorAll('button');
      (first[0] as HTMLButtonElement).click();
      expect((drills[0] as DashboardDrill).target).toBe('project');
      expect((drills[0] as DashboardDrill).projectId).toBe(w.findings[0].projects[0].id);
      expect((drills[0] as DashboardDrill).departmentId).toBe(w.findings[0].projects[0].departmentKey!);
      expect((drills[0] as DashboardDrill).departmentId).toBeTruthy();
      (first[1] as HTMLButtonElement).click();
      const list = drills[1] as RowDrill;
      expect(list.title).toBe('MS-006 Vendor selected');
      expect(list.subtitle).toBe('Gate in a freeze');
      expect(list.rows.map(r => r.code)).toEqual(['MS-006']);
      const cluster = all(f, '.wl__item')[3].querySelectorAll('button');
      (cluster[0] as HTMLButtonElement).click();
      expect((last(drills) as RowDrill).rows.length).toBe(w.findings[3].count!);
    });

    it('nothing found; no rule on; the office to choose', () => {
      const none = create('roadmap.watch-list', w5().watchNone).f;
      expect(words(el(none).querySelector('.panel-empty'))).toBe('Nothing to watch: no rule found anything up to May 2027.');
      const off = create('roadmap.watch-list', { ...w5().watchNone, rules: [] }).f;
      expect(words(el(off).querySelector('.panel-empty'))).toBe('No rule is switched on for this widget.');
      const choose = create('roadmap.watch-list', w5().watchChoose).f;
      expect(text(choose)).toContain(w5().watchChoose.message!);
    });
  });
});
