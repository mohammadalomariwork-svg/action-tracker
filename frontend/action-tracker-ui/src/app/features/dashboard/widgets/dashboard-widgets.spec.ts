import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NgZone } from '@angular/core';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { BaseChartDirective, NG_CHARTS_CONFIGURATION } from 'ng2-charts';

import { WidgetKey, WidgetRef, WidgetState } from '../../../models/dashboard-widget.model';
import { DrilldownRequest } from '../shared/drilldown.model';
import { DashboardWidget } from './dashboard-widget';
import { WIDGET_REGISTRY } from './widget-registry';
import { NO_RECORDS, WIDGET_DATA } from './testing/widget-test-data';
import { NO_LINKED_STRATEGY } from './widget-empty';
import { db2 } from '../../../shared/testing/db2-fixtures';

// WO-2026-11 D-2: every registered widget draws from a WidgetState, shows loading and
// failure itself, emits its drill-downs (charts inside Angular's zone), carries its
// stored widget's ref on action drill-downs, and — when it draws a chart — provides
// Chart.js itself so it works on any page.

type AnyWidget = DashboardWidget<unknown>;

function create(key: WidgetKey, state: WidgetState<unknown>, extra: Record<string, unknown> = {}): ComponentFixture<AnyWidget> {
  const fixture = TestBed.createComponent(WIDGET_REGISTRY.get(key)!.component) as ComponentFixture<AnyWidget>;
  fixture.componentRef.setInput('state', state);
  for (const [name, value] of Object.entries(extra)) fixture.componentRef.setInput(name, value);
  fixture.detectChanges();
  return fixture;
}
const loaded = (key: WidgetKey) => ({ data: WIDGET_DATA[key], loading: false, failed: false });
const text = (f: ComponentFixture<unknown>) => (f.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ').trim();
const STAT_ROWS = new Set(['actions.stats', 'actions.summary', 'projects.stats', 'projects.portfolio', 'strategy.stats', 'portfolio.stats',
  'project.stats',   // WO-2026-12 W-3
  'office.actions-stats']);   // WO-2026-12 W-4

describe('Dashboard widgets (WO-2026-11 D-2)', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
  });

  it('there is sample data for every registered widget', () => {
    expect([...WIDGET_REGISTRY.keys()].filter(k => !(k in WIDGET_DATA))).toEqual([]);
  });

  for (const key of WIDGET_REGISTRY.keys()) {
    describe(key, () => {
      it('draws its data', () => {
        const f = create(key, loaded(key));
        expect(text(f).length).toBeGreaterThan(0);
        expect(f.nativeElement.querySelector('app-widget-status .chart-skel, app-widget-status .empty-panel')).toBeNull();
      });

      it('shows a loading state, and a failure that offers to try again', () => {
        const loading = create(key, { data: null, loading: true, failed: false });
        expect(loading.nativeElement.querySelector('.chart-skel, .ds__skel, .sk-row')).withContext('loading').not.toBeNull();

        const failed = create(key, { data: null, loading: false, failed: true });
        if (STAT_ROWS.has(key)) {
          // A failed stat row shows dashes, not zeros.
          const values = [...failed.nativeElement.querySelectorAll('.ds__value')].map((v: Element) => v.textContent!.trim());
          expect(values.length).toBeGreaterThan(0);
          values.forEach(v => expect(v).toBe('—'));
        } else {
          let retried = 0;
          failed.componentInstance.retry.subscribe(() => retried++);
          const button = [...failed.nativeElement.querySelectorAll('button')].find((b: HTMLButtonElement) => b.textContent!.includes('Try again')) as HTMLButtonElement;
          expect(button).withContext('Try again').toBeDefined();
          button.click();
          expect(retried).toBe(1);
        }
      });
    });
  }

  it('a panel with nothing to draw says so: no blank chart, no table without rows (WO-2026-11 D-3)', () => {
    for (const key of WIDGET_REGISTRY.keys()) {
      if (STAT_ROWS.has(key) || !(key in NO_RECORDS)) continue;
      const f = create(key, { data: NO_RECORDS[key], loading: false, failed: false });
      expect(f.nativeElement.querySelector('canvas, tbody')).withContext(key).toBeNull();
      expect(f.nativeElement.querySelector('.panel-empty, .rb-empty')?.textContent.trim().length ?? 0).withContext(key).toBeGreaterThan(10);
      expect(text(f)).withContext(key).not.toContain('Try again');
    }
  });

  describe('chart widgets', () => {
    const chartKeys = () => [...WIDGET_REGISTRY.keys()].filter(key => {
      const f = create(key, loaded(key));
      return f.debugElement.queryAll(By.directive(BaseChartDirective)).length > 0;
    });

    it('are the expected ones', () => {
      expect(chartKeys().sort()).toEqual([
        'actions.by-age', 'actions.by-due', 'actions.by-priority', 'actions.created-vs-completed', 'actions.my-actions', 'actions.status',
        'projects.health', 'projects.progress-bands', 'projects.status', 'projects.type-split', 'risks.by-rating', 'strategy.kpi-health',
      ]);
    });

    it('each provides Chart.js itself (provideCharts on the component)', () => {
      for (const key of chartKeys()) {
        const f = create(key, loaded(key));
        const config = f.debugElement.injector.get(NG_CHARTS_CONFIGURATION, null, { self: true });
        expect(config?.registerables?.length).withContext(key).toBeGreaterThan(0);
      }
    });

    it('each runs a segment click inside Angular\'s zone and opens a drill-down', () => {
      const zone = TestBed.inject(NgZone);
      for (const key of chartKeys()) {
        const f = create(key, loaded(key));
        for (const chart of f.debugElement.queryAll(By.directive(BaseChartDirective))) {
          const options = chart.injector.get(BaseChartDirective).options as { onClick?: (e: unknown, els: unknown[]) => void } | undefined;
          if (!options?.onClick) continue;   // the created-vs-completed trend has no drill-down
          const seen: boolean[] = [];
          const sub = f.componentInstance.drill.subscribe(() => seen.push(NgZone.isInAngularZone()));
          zone.runOutsideAngular(() => options.onClick!({}, [{ index: 0, datasetIndex: 0 }]));
          sub.unsubscribe();
          expect(seen).withContext(key).toEqual([true]);
        }
      }
    });
  });

  describe('drill-downs of a stored widget', () => {
    const ref: WidgetRef = { dashboardId: 'D1', widgetId: 'W9' };

    it('an action list carries the widget, so the drawer uses its scoped route', () => {
      const f = create('actions.stats', loaded('actions.stats'), { widgetRef: ref });
      const got: DrilldownRequest[] = [];
      f.componentInstance.drill.subscribe(r => got.push(r as DrilldownRequest));
      (f.nativeElement.querySelector('app-dash-stat button') as HTMLButtonElement).click();
      expect(got[0]).toEqual(jasmine.objectContaining({ kind: 'actions', filter: {}, widget: ref }));
    });

    it('without a ref an action list has none', () => {
      const f = create('actions.stats', loaded('actions.stats'));
      const got: DrilldownRequest[] = [];
      f.componentInstance.drill.subscribe(r => got.push(r as DrilldownRequest));
      (f.nativeElement.querySelector('app-dash-stat button') as HTMLButtonElement).click();
      expect('widget' in got[0]).toBeFalse();
    });

    it('rows built from the widget\'s own data carry it too (WO-2026-11 D-5): their deeper levels use its routes', () => {
      const f = create('projects.stats', loaded('projects.stats'), { widgetRef: ref });
      const got: DrilldownRequest[] = [];
      f.componentInstance.drill.subscribe(r => got.push(r as DrilldownRequest));
      (f.nativeElement.querySelector('app-dash-stat button') as HTMLButtonElement).click();
      expect(got[0].kind).toBe('rows');
      expect(got[0].widget).toEqual(ref);
    });
  });

  describe('settings', () => {
    it('topN sets the rows before "Show all" and the table length; the default applies without one', () => {
      const ranked = (key: WidgetKey, settings: object) =>
        create(key, loaded(key), { settings }).nativeElement.querySelectorAll('.rb-row').length;
      expect(ranked('actions.by-workspace', {})).toBe(8);
      expect(ranked('actions.by-workspace', { topN: 3 })).toBe(3);
      expect(ranked('staff.team-activity', {})).toBe(10);
      expect(ranked('staff.workload', {})).toBe(8);
      expect(ranked('strategy.objectives-ranked', {})).toBe(6);
      expect(ranked('actions.by-tag', { topN: 4 })).toBe(4);
      const rows = (key: WidgetKey, settings: object) =>
        create(key, loaded(key), { settings }).nativeElement.querySelectorAll('tbody tr').length;
      expect(rows('projects.attention', {})).toBe(8);
      expect(rows('projects.attention', { topN: 2 })).toBe(2);
      expect(rows('strategy.kpis-weakest', { topN: 5 })).toBe(5);
      expect(rows('risks.top-open', { topN: 3 })).toBe(3);
      expect(rows('projects.behind-baseline', { topN: 2 })).toBe(2);
    });

    it('an invalid stored value takes the default, as on the server', () => {
      const n = (settings: object) => create('actions.by-workspace', loaded('actions.by-workspace'), { settings }).nativeElement.querySelectorAll('.rb-row').length;
      expect(n({ topN: 0 })).toBe(8);
      expect(n({ topN: 51 })).toBe(8);
      expect(n({ topN: 2.5 })).toBe(8);
    });

    it('weeks names the trend\'s length', () => {
      expect(text(create('actions.created-vs-completed', loaded('actions.created-vs-completed')))).toContain('Last 8 weeks');
      expect(text(create('actions.created-vs-completed', loaded('actions.created-vs-completed'), { settings: { weeks: 12 } }))).toContain('Last 12 weeks');
    });
  });

  describe('new widgets', () => {
    function drills(key: WidgetKey, click: (el: HTMLElement) => void): DrilldownRequest[] {
      const f = create(key, loaded(key));
      const got: DrilldownRequest[] = [];
      f.componentInstance.drill.subscribe(r => got.push(r as DrilldownRequest));
      click(f.nativeElement);
      return got;
    }

    it('by tag: one row per tag id, with its workspace; a row lists its items by tag id', () => {
      const f = create('actions.by-tag', loaded('actions.by-tag'));
      const labels = [...f.nativeElement.querySelectorAll('.rb-row')].map((r: Element) => r.textContent!.replace(/\s+/g, ' '));
      expect(labels[0]).toContain('urgent'); expect(labels[0]).toContain('Workspace 0');
      expect(labels[1]).toContain('urgent'); expect(labels[1]).toContain('Workspace 1');
      const got = drills('actions.by-tag', el => (el.querySelectorAll('.rb-row')[1] as HTMLElement).click());
      expect(got[0]).toEqual(jasmine.objectContaining({ kind: 'actions', scope: 'all', filter: { tagIds: ['T1'] }, title: 'Tag: urgent' }));
    });

    it('by classification: a row lists exactly the projects it counted; "Not classified" and inactive are named', () => {
      const f = create('projects.by-classification', loaded('projects.by-classification'));
      const rows = [...f.nativeElement.querySelectorAll('.rb-row')].map((r: Element) => r.textContent!.replace(/\s+/g, ' '));
      expect(rows.length).toBe(3);
      expect(rows[1]).toContain('inactive');
      expect(rows[2]).toContain('Not classified');
      const got = drills('projects.by-classification', el => (el.querySelectorAll('.rb-row')[0] as HTMLElement).click());
      expect(got[0].kind).toBe('rows');
      expect((got[0] as { rows: { code?: string }[] }).rows.map(r => r.code)).toEqual(['PRJ-0', 'PRJ-1']);
    });

    it('behind baseline: projects and milestones, most days behind first, each with its slip', () => {
      const f = create('projects.behind-baseline', loaded('projects.behind-baseline'));
      const rows = [...f.nativeElement.querySelectorAll('tbody tr')].map((r: Element) => r.textContent!.replace(/\s+/g, ' ').trim());
      const slips = [...f.nativeElement.querySelectorAll('tbody tr td:last-child')].map((td: Element) => td.textContent!.trim());
      expect(slips).toEqual(['45d', '20d', '10d', '10d']);
      expect(rows[2]).toContain('Project'); expect(rows[3]).toContain('Milestone');   // a project before a milestone on a tie
      const got = drills('projects.behind-baseline', el => (el.querySelector('.dp__actions button') as HTMLElement).click());
      expect((got[0] as { rows: unknown[] }).rows.length).toBe(4);
    });

    it('risks by rating: a segment lists the active risks of that rating, each leading to its page', () => {
      const got = drills('risks.by-rating', el => (el.querySelectorAll('.dl__item')[1] as HTMLElement).click());
      const rows = (got[0] as { title: string; rows: { code?: string; link: unknown[] }[] });
      expect(rows.title).toBe('High risks');
      expect(rows.rows.map(r => r.code)).toEqual(['RISK-002']);
      expect(rows.rows[0].link).toEqual(['/projects', 'P1', 'risks', 'R2']);
    });

    it('top risks: "View all" lists every active risk', () => {
      const got = drills('risks.top-open', el => (el.querySelector('.dp__actions button') as HTMLElement).click());
      expect((got[0] as { rows: unknown[] }).rows.length).toBe(10);
    });

    it('portfolio: the Overview\'s six figures', () => {
      const f = create('projects.portfolio', loaded('projects.portfolio'));
      const cards = [...f.nativeElement.querySelectorAll('app-dash-stat')].map((c: Element) =>
        `${c.querySelector('.ds__value')!.textContent!.trim()} ${c.querySelector('.ds__label')!.textContent!.trim()}`);
      expect(cards).toEqual(['5 Total workspaces', '10 Total projects', '3 Strategic projects', '7 Operational projects',
        '45% Project completion rate', '70% Project on-time delivery']);
    });
  });

  describe('WO-2026-15 DB-2: the chosen workspaces have no strategy (Q11)', () => {
    const PANELS: WidgetKey[] = ['strategy.kpi-health', 'strategy.objectives-ranked', 'strategy.kpis-weakest', 'strategy.projects', 'strategy.plans'];

    it('each strategy panel says so in one sentence, instead of its usual empty text', () => {
      const none = db2().noneByKey;
      for (const key of PANELS) {
        const f = create(key, { data: none[key], loading: false, failed: false });
        expect(f.nativeElement.querySelector('canvas, tbody')).withContext(key).toBeNull();
        expect(f.nativeElement.querySelector('.panel-empty, .rb-empty')?.textContent.trim()).withContext(key).toBe(NO_LINKED_STRATEGY);
      }
    });

    it('without the flag a panel keeps its usual empty text', () => {
      for (const key of PANELS) {
        if (!(key in NO_RECORDS)) continue;
        const f = create(key, { data: NO_RECORDS[key], loading: false, failed: false });
        expect(text(f)).withContext(key).not.toContain(NO_LINKED_STRATEGY);
      }
    });
  });
});
