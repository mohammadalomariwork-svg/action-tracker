import { ComponentFixture, TestBed } from '@angular/core/testing';
import { computed, signal } from '@angular/core';
import { Router, provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { WidgetKey, WidgetState } from '../../../../models/dashboard-widget.model';
import { ActionDrill, DashboardDrill, RowDrill, WidgetDrill } from '../../shared/drilldown.model';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WIDGET_REGISTRY } from '../widget-registry';
import { emptyGroups, isWidgetEmpty } from '../widget-empty';
import { forecastTone, portfolioMilestoneDrillRow, portfolioProjectDrillRow } from '../drill-rows';
import { ragClass } from '../../shared/rag.component';
import { w1 } from '../../../../shared/testing/w1-fixtures';

// WO-2026-12 W-1: the six portfolio overview widgets draw the server's figures, label every "vs plan" as Actions done
// against the planned % (AM-11), show RAG by colour and word, list exactly a figure's rows behind it, and drill to the
// dashboard's targets (F-8) — a department, a project, the tracker, the roadmap, the type filter — only where they lead.

type AnyWidget = DashboardWidget<unknown>;
const OFFICE = 'a1000000-0000-4000-8000-000000000001';
const D1 = 'a1000000-0000-4000-8000-0000000000d1';

/** A navigator as the dashboard page provides it, with what the dashboard offers. */
function navigatorStub(offers: { department?: boolean; type?: boolean; tracker?: boolean; roadmap?: boolean; projectType?: string | null } = {}) {
  const type = signal(offers.projectType ?? null);
  const set: (string | null)[] = [];
  return {
    set,
    stub: {
      departmentDrillOffered: computed(() => !!offers.department),
      typeFilterOffered: computed(() => !!offers.type),
      projectType: computed(() => type()),
      tracker: computed(() => offers.tracker ? { id: 'T' } : null),
      roadmap: computed(() => offers.roadmap ? { id: 'R' } : null),
      setProjectType: (t: string | null) => { set.push(t); type.set(t); },
    },
  };
}

function setUp(navigator?: object) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
      ...(navigator ? [{ provide: DashboardNavigator, useValue: navigator }] : []),
    ],
  });
}

function create(key: WidgetKey, data: unknown, settings: object = {}): { f: ComponentFixture<AnyWidget>; drills: WidgetDrill[] } {
  const f = TestBed.createComponent(WIDGET_REGISTRY.get(key)!.component) as ComponentFixture<AnyWidget>;
  f.componentRef.setInput('state', { data, loading: false, failed: false } as WidgetState<unknown>);
  f.componentRef.setInput('settings', settings);
  f.detectChanges();
  const drills: WidgetDrill[] = [];
  f.componentInstance.drill.subscribe(d => drills.push(d));
  return { f, drills };
}

const el = (f: ComponentFixture<unknown>) => f.nativeElement as HTMLElement;
const text = (f: ComponentFixture<unknown>) => el(f).textContent!.replace(/\s+/g, ' ').trim();
const buttonByLabel = (f: ComponentFixture<unknown>, label: string) =>
  el(f).querySelector(`[aria-label="${label}"]`) as HTMLButtonElement;
const tile = (f: ComponentFixture<unknown>, label: string) =>
  [...el(f).querySelectorAll('app-dash-stat')].find(t => t.querySelector('.ds__label')?.textContent?.trim() === label)!;
const rows = (d: WidgetDrill) => (d as RowDrill).rows;

describe('Portfolio overview widgets (WO-2026-12 W-1)', () => {
  describe('portfolio.stats', () => {
    beforeEach(() => setUp());

    it('draws the tiles chosen, in the order chosen, with their figures and detail lines', () => {
      const data = w1().stats;
      data.tiles = ['doneVsPlan', 'active', 'officeActions'];
      const { f } = create('portfolio.stats', data);
      const labels = [...el(f).querySelectorAll('.ds__label')].map(l => l.textContent!.trim());
      expect(labels).toEqual(['Actions done vs plan', 'Active projects', 'Office actions open']);
      expect(tile(f, 'Active projects').textContent).toContain('2 strategic · 2 operational');
      expect(tile(f, 'Office actions open').textContent).toContain('2 overdue · 1 due in 7 days');
    });

    it('AM-11: "vs plan" is Actions done against the planned % of the projects with a baseline — never Completion', () => {
      const { f } = create('portfolio.stats', w1().stats);
      const t = tile(f, 'Actions done vs plan');
      expect(t.querySelector('.ds__value')!.textContent!.trim()).toBe('46.7%');
      expect(t.textContent).toContain('Plan 55% · 8.3 pts behind · 3 projects');
      expect(text(f)).not.toContain('Completion');
    });

    it('health is a RAG mix with the three counts in words', () => {
      const { f } = create('portfolio.stats', w1().stats);
      expect(tile(f, 'Health').querySelector('.rag-mix__words')!.textContent).toBe('2 Green, 1 Amber, 1 Red');
      expect(tile(f, 'Health').querySelectorAll('.rag-mix__seg').length).toBe(3);
    });

    it('each tile lists exactly the rows behind its figure', () => {
      const { f, drills } = create('portfolio.stats', w1().stats);
      const open = (label: string) => { (tile(f, label).querySelector('button') as HTMLButtonElement).click(); return drills[drills.length - 1]; };
      expect(rows(open('Active projects')).length).toBe(4);
      expect(rows(open('Active projects')).map(r => r.badge)).toEqual(['Red', 'Amber', 'Green', 'Green']);
      expect(rows(open('Behind schedule')).length).toBe(2);
      expect(rows(open('Actions done vs plan')).length).toBe(3);
      expect(rows(open('Milestones on time')).length).toBe(4);
      expect(rows(open('Milestones next 30 days')).length).toBe(3);
      const decisions = rows(open('Decisions pending'));
      expect(decisions.map(r => r.meta)).toEqual(['2 decisions', '1 decision']);
      expect(decisions[0].linkQuery).toEqual({ view: 'decisions' });
      expect(rows(open('Active high risks')).map(r => r.linkQuery)).toEqual([{ view: 'risks' }]);
      const actions = open('Office actions open') as ActionDrill;
      expect(actions.kind).toBe('actions');
      expect(actions.filter).toEqual({ createdByOfficeOf: OFFICE, openOnly: true });
    });

    it('not Ready: the sentence instead of the figures', () => {
      const { f } = create('portfolio.stats', w1().statsChoose);
      expect(text(f)).toBe('Choose a workspace to see its figures.');
      expect(el(f).querySelector('app-dash-stat')).toBeNull();
    });
  });

  describe('portfolio.department-health', () => {
    it('one row per department with the columns chosen; numbers list their rows', () => {
      setUp();
      const { f, drills } = create('portfolio.department-health', w1().departmentHealth);
      const heads = [...el(f).querySelectorAll('thead th')].map(t => t.textContent!.trim());
      expect(heads).toEqual(['Department', 'Strategic', 'Operational', 'RAG', 'Actions done / plan', 'Milestones 30 days',
        'Overdue milestones', 'Office actions', 'Overdue office actions', 'Trend']);
      const bodyRows = el(f).querySelectorAll('tbody tr');
      expect(bodyRows.length).toBe(3);
      expect(bodyRows[0].textContent).toContain('Head: Hessa Head');
      expect(bodyRows[0].textContent).toContain('35% / 50%');
      expect(bodyRows[2].textContent).toContain('No baseline');
      expect(bodyRows[2].textContent).toContain('No trend yet');
      expect(bodyRows[0].querySelector('.trend--worse')!.textContent).toContain('Worse');
      // A full-width table: the RAG counts stay on one line (no `wrap`).
      expect(el(f).querySelectorAll('.rag-mix--wrap').length).toBe(0);

      buttonByLabel(f, 'RAG of Digital Services: 0 green, 1 amber, 1 red').click();
      expect(rows(drills[0]).length).toBe(2);
      buttonByLabel(f, '1 overdue milestones in Digital Services').click();
      expect(rows(drills[1]).map(r => r.code)).toEqual(['MS-003']);
      buttonByLabel(f, '3 open office actions in Digital Services').click();
      expect(drills[2]).toEqual(jasmine.objectContaining({
        kind: 'actions', filter: { createdByOfficeOf: OFFICE, openOnly: true }, context: { departmentId: D1 },
      }));
      buttonByLabel(f, '1 overdue office actions in Digital Services').click();
      expect((drills[3] as ActionDrill).filter).toEqual({ createdByOfficeOf: OFFICE, overdueOnly: true });
    });

    it('a department opens the department target (F-8) where the dashboard has one; else its projects', () => {
      const nav = navigatorStub({ department: true });
      setUp(nav.stub);
      const { f, drills } = create('portfolio.department-health', w1().departmentHealth);
      (el(f).querySelector('tbody .row-btn') as HTMLButtonElement).click();
      expect(drills).toEqual([{ kind: 'dashboard', target: 'department', departmentId: D1 } as DashboardDrill]);
    });

    it('without a department drill the name lists the department\'s projects', () => {
      setUp(navigatorStub().stub);
      const { f, drills } = create('portfolio.department-health', w1().departmentHealth);
      (el(f).querySelector('tbody .row-btn') as HTMLButtonElement).click();
      expect(drills[0].kind).toBe('rows');
      expect(rows(drills[0]).length).toBe(2);
    });
  });

  describe('portfolio.attention', () => {
    it('worst first: RAG in words, the issue and the ask as text, variance in working days', () => {
      setUp();
      const { f } = create('portfolio.attention', w1().attention);
      const bodyRows = el(f).querySelectorAll('tbody tr');
      expect(bodyRows.length).toBe(2);
      expect(bodyRows[0].querySelector('app-rag-badge')!.textContent!.trim()).toBe('Red');
      expect(bodyRows[0].querySelector('.rag--red')).not.toBeNull();
      expect(bodyRows[0].textContent).toContain('Vendor <contract> signed three weeks late');   // text, never markup
      expect(bodyRows[0].querySelector('contract')).toBeNull();
      expect(bodyRows[0].textContent).toContain('From the last status update');
      expect(bodyRows[0].textContent).toContain('+12');
      expect(bodyRows[1].textContent).toContain('Top active risk or issue');
      expect(bodyRows[1].textContent).toContain('Stale update');
    });

    it('topN rows; "View all" lists every one in the server\'s order', () => {
      setUp();
      const { f, drills } = create('portfolio.attention', w1().attention, { topN: 1 });
      expect(el(f).querySelectorAll('tbody tr').length).toBe(1);
      ([...el(f).querySelectorAll('button')].find(b => b.textContent!.includes('View all 2')) as HTMLButtonElement).click();
      expect(rows(drills[0]).map(r => r.code)).toEqual(['PRJ-2026-071', 'PRJ-2026-072']);
    });

    it('a project opens the project target (else its page); a decision ask opens the project\'s Decisions', () => {
      setUp();
      const router = TestBed.inject(Router);
      const navigate = spyOn(router, 'navigate').and.resolveTo(true);
      const { f, drills } = create('portfolio.attention', w1().attention);
      (el(f).querySelector('tbody .row-btn') as HTMLButtonElement).click();
      expect(drills[0]).toEqual({ kind: 'dashboard', target: 'project', projectId: 'a1000000-0000-4000-8000-0000000000b1', departmentId: D1 });
      const ask = [...el(f).querySelectorAll('tbody .row-btn')].find(b => b.textContent!.includes('Approve the change of vendor')) as HTMLButtonElement;
      ask.click();
      expect(navigate).toHaveBeenCalledWith(['/projects', 'a1000000-0000-4000-8000-0000000000b1'], { queryParams: { view: 'decisions' } });
    });

    it('red only, none red: says so', () => {
      setUp();
      expect(text(create('portfolio.attention', w1().attentionRedOnly).f)).toContain('No project is red.');
    });
  });

  describe('office.actions-by-department', () => {
    it('departments, the total and the ageing; every number and bar lists its items', () => {
      setUp();
      const { f, drills } = create('office.actions-by-department', w1().officeActions);
      const bodyRows = el(f).querySelectorAll('tbody tr');
      expect(bodyRows.length).toBe(4);
      expect(bodyRows[3].classList).toContain('total');
      expect(bodyRows[3].textContent).toContain('71.4%');
      expect(el(f).querySelectorAll('.age-bar').length).toBe(4);

      buttonByLabel(f, '1 office actions due in 7 days, Digital Services').click();
      expect(drills[0]).toEqual(jasmine.objectContaining({ filter: { createdByOfficeOf: OFFICE, dueBucket: 'next7' }, context: { departmentId: D1 } }));
      buttonByLabel(f, '4 of 5 closed on time, Digital Services').click();
      expect(drills[1]).toEqual(jasmine.objectContaining({ measure: 'onTime', groupByStatus: false, filter: { createdByOfficeOf: OFFICE } }));
      buttonByLabel(f, '6 open office actions, Total').click();
      expect('context' in drills[2]).toBeFalse();
      buttonByLabel(f, '1 open office actions 60+ days old').click();
      expect((drills[3] as ActionDrill).filter).toEqual({ createdByOfficeOf: OFFICE, officeAgeBucket: '60+' });
    });

    it('"Open tracker" and the department links only where the dashboard offers them', () => {
      setUp();
      const plain = create('office.actions-by-department', w1().officeActions).f;
      expect(text(plain)).not.toContain('Open tracker');
      expect(plain.nativeElement.querySelector('tbody .row-btn')).toBeNull();
      TestBed.resetTestingModule();
      setUp(navigatorStub({ department: true, tracker: true }).stub);
      const { f, drills } = create('office.actions-by-department', w1().officeActions);
      ([...el(f).querySelectorAll('button')].find(b => b.textContent!.includes('Open tracker')) as HTMLButtonElement).click();
      expect(drills[0]).toEqual({ kind: 'dashboard', target: 'tracker' });
      expect(el(f).querySelectorAll('tbody .row-btn').length).toBe(3);
    });

    it('an office without an org unit: one row and the note', () => {
      setUp(navigatorStub({ department: true }).stub);
      const { f } = create('office.actions-by-department', w1().officeNoOrgUnit);
      expect(text(f)).toContain('This workspace has no org unit yet.');
      expect(el(f).querySelector('tbody .row-btn')).toBeNull();
      expect(el(f).querySelector('.ageing')).toBeNull();
    });
  });

  describe('portfolio.type-split', () => {
    it('rows of projects, RAG mix, Actions done and plan; numbers list their projects', () => {
      setUp();
      const { f, drills } = create('portfolio.type-split', w1().typeSplit);
      const bodyRows = el(f).querySelectorAll('tbody tr');
      expect(bodyRows.length).toBe(2);
      expect(bodyRows[0].textContent).toContain('50%');
      expect(bodyRows[0].textContent).toContain('60%');
      // A third-width table: the RAG counts may wrap between items (`wrap`), never inside one.
      expect(el(f).querySelectorAll('tbody .rag-mix--wrap').length).toBe(2);
      buttonByLabel(f, '1 Strategic projects behind schedule').click();
      expect(rows(drills[0]).map(r => r.code)).toEqual(['PRJ-2026-071']);
      (el(f).querySelector('tbody .row-btn') as HTMLButtonElement).click();   // no type filter here: the projects
      expect(rows(drills[1]).length).toBe(2);
    });

    it('a row without a project with a baseline says "No baseline", not 0%', () => {
      setUp();
      const data = w1().typeSplit;
      data.rows[1] = { ...data.rows[1], compared: 0, actionsDone: null, plan: null, gapPoints: null };
      const second = el(create('portfolio.type-split', data).f).querySelectorAll('tbody tr')[1];
      expect(second.textContent).toContain('No baseline');
      expect(second.textContent).not.toContain('0% /');
    });

    it('a type row sets, then clears, the dashboard\'s type filter where its filter bar offers one', () => {
      const nav = navigatorStub({ type: true });
      setUp(nav.stub);
      const { f, drills } = create('portfolio.type-split', w1().typeSplit);
      (el(f).querySelector('tbody .row-btn') as HTMLButtonElement).click();
      expect(nav.set).toEqual(['Strategic']);
      f.detectChanges();
      expect(el(f).querySelector('tbody tr')!.classList).toContain('is-picked');
      (el(f).querySelector('tbody .row-btn') as HTMLButtonElement).click();
      expect(nav.set).toEqual(['Strategic', null]);
      expect(drills).toEqual([]);
    });
  });

  describe('portfolio.upcoming-gates', () => {
    it('overdue first, gates and key milestones marked, forecast in words; a row opens the milestone', () => {
      setUp();
      const navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
      const { f } = create('portfolio.upcoming-gates', w1().gates);
      const bodyRows = el(f).querySelectorAll('tbody tr');
      expect(bodyRows.length).toBe(3);
      expect(bodyRows[0].textContent).toContain('Overdue');
      expect(bodyRows[0].querySelector('.chip--bad')).not.toBeNull();
      expect(bodyRows[0].textContent).toContain('Gate');
      expect(bodyRows[1].textContent).toContain('Key');
      expect(text(f)).toContain('Next 30 days · 1 overdue');
      (bodyRows[0] as HTMLElement).click();
      expect(navigate).toHaveBeenCalledWith(['/projects', 'a1000000-0000-4000-8000-0000000000b1', 'milestones', 'a1000000-0000-4000-8000-0000000000c1']);
    });

    it('topN rows and "View all"; "Open roadmap" only with a roadmap target', () => {
      setUp();
      const { f } = create('portfolio.upcoming-gates', w1().gates, { topN: 2 });
      expect(el(f).querySelectorAll('tbody tr').length).toBe(2);
      expect(text(f)).toContain('View all 3');
      expect(text(f)).not.toContain('Open roadmap');
      TestBed.resetTestingModule();
      setUp(navigatorStub({ roadmap: true }).stub);
      const { f: g, drills } = create('portfolio.upcoming-gates', w1().gates);
      ([...el(g).querySelectorAll('button')].find(b => b.textContent!.includes('Open roadmap')) as HTMLButtonElement).click();
      expect(drills).toEqual([{ kind: 'dashboard', target: 'roadmap' }]);
    });

    it('nothing due: says so', () => {
      setUp();
      expect(text(create('portfolio.upcoming-gates', w1().gatesNone).f)).toContain('No gate or key milestone is due in the next 14 days or overdue.');
    });
  });

  // ── The panel's header (housekeeping HK-1) ─────────────────────────────────────
  describe('"View all N" and "Open roadmap" sit in the header of the panel, not its body', () => {
    const inHeader = (f: ComponentFixture<unknown>, label: string) => {
      const button = [...el(f).querySelectorAll('button')].find(b => b.textContent!.includes(label)) as HTMLButtonElement | undefined;
      expect(button).withContext(label).toBeTruthy();
      expect(button!.closest('.dp__actions')).withContext(label).not.toBeNull();
      expect(button!.closest('.dp__body')).withContext(label).toBeNull();
      return button!;
    };

    it('portfolio.attention', () => {
      setUp();
      const { f, drills } = create('portfolio.attention', w1().attention, { topN: 1 });
      inHeader(f, 'View all 2').click();
      expect(rows(drills[0]).length).toBe(2);
    });

    it('portfolio.upcoming-gates without a roadmap target', () => {
      setUp();
      const { f } = create('portfolio.upcoming-gates', w1().gates, { topN: 2 });
      inHeader(f, 'View all 3');
      expect(el(f).querySelectorAll('.dp__actions button').length).toBe(1);
    });

    it('portfolio.upcoming-gates with a roadmap target: both, and nothing of them in the body', () => {
      setUp(navigatorStub({ roadmap: true }).stub);
      const { f, drills } = create('portfolio.upcoming-gates', w1().gates, { topN: 2 });
      inHeader(f, 'Open roadmap');
      inHeader(f, 'View all 3').click();
      expect(rows(drills[0]).length).toBe(3);
      expect(el(f).querySelector('.dp__body')!.textContent).not.toContain('View all');
    });

    it('no "View all" when every row is drawn', () => {
      setUp();
      expect(text(create('portfolio.attention', w1().attention).f)).not.toContain('View all');
      expect(text(create('portfolio.upcoming-gates', w1().gates).f)).not.toContain('View all');
    });
  });

  describe('the portfolio row kinds (drill-rows.ts)', () => {
    it('a project: RAG badge and tone, Actions done against plan in words — never Completion', () => {
      const row = portfolioProjectDrillRow(w1().stats.projects[0]);
      expect(row.badge).toBe('Red');
      expect(row.badgeTone).toBe('bad');
      expect(row.progressLabel).toBe('Actions done 30% · plan 55%');
      expect(row.meta).toBe('12 working days behind');
      expect(portfolioProjectDrillRow(w1().stats.projects[3]).progressLabel).toBe('Actions done 20% · no baseline');
    });

    it('a milestone: forecast tone, its page', () => {
      const m = w1().gates.milestones[0];
      expect(portfolioMilestoneDrillRow(m).link).toEqual(['/projects', m.projectId, 'milestones', m.id]);
      expect(forecastTone(m)).toBe('bad');
      expect(forecastTone({ forecast: 'DoneLate', overdue: false })).toBe('warn');
      expect(forecastTone({ forecast: 'OnTrack', overdue: false })).toBe('good');
      // Overdue by the flag alone (an open milestone past its day whose forecast still reads At risk) is bad.
      expect(forecastTone({ forecast: 'AtRisk', overdue: true })).toBe('bad');
      expect(forecastTone({ forecast: 'AtRisk', overdue: false })).toBe('warn');
    });

    it('a RAG word keeps its tone class; anything else has none', () => {
      expect(['Red', 'Amber', 'Green', '', 'red'].map(ragClass)).toEqual(['red', 'amber', 'green', 'none', 'none']);
    });
  });

  describe('empty rules', () => {
    it('only a Ready office without projects gives way to one message; a sentence is never "empty"', () => {
      const W = w1();
      const none = { ...W.stats, projects: [], milestones: [] };
      const widgets = [
        { id: 's', widgetKey: 'portfolio.stats' as WidgetKey }, { id: 'h', widgetKey: 'portfolio.department-health' as WidgetKey },
        { id: 'a', widgetKey: 'portfolio.attention' as WidgetKey }, { id: 'g', widgetKey: 'portfolio.upcoming-gates' as WidgetKey },
        { id: 'o', widgetKey: 'office.actions-by-department' as WidgetKey },
      ];
      const data: Record<string, unknown> = {
        s: none, h: { ...W.departmentHealth, departments: [], projects: [] }, a: { ...W.attention, rows: [] }, g: W.gatesNone, o: W.officeActions,
      };
      expect([...emptyGroups(widgets, id => data[id]).keys()].sort()).toEqual(['a', 'g', 'h']);
      expect(isWidgetEmpty('portfolio.attention', { ...W.attention, state: 'ChooseWorkspace', rows: [] })).toBeFalse();
      const choose = (id: string) => ({ ...(data[id] as object), state: 'ChooseWorkspace' });
      expect(emptyGroups(widgets, choose).size).toBe(0);
    });

    it('the tiles alone can say the office has no projects: an empty attention list gives way', () => {
      const W = w1();
      const widgets = [{ id: 's', widgetKey: 'portfolio.stats' as WidgetKey }, { id: 'a', widgetKey: 'portfolio.attention' as WidgetKey }];
      const data: Record<string, unknown> = { s: { ...W.stats, projects: [], milestones: [] }, a: { ...W.attention, rows: [] } };
      expect([...emptyGroups(widgets, id => data[id]).entries()]).toEqual([['a', 'portfolio']]);
      data['s'] = W.stats;   // the office has projects: the attention panel says its own sentence
      expect(emptyGroups(widgets, id => data[id]).size).toBe(0);
    });
  });
});
