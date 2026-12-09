import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { WidgetKey, WidgetState } from '../../../../models/dashboard-widget.model';
import { DashboardWidget } from '../dashboard-widget';
import { WIDGET_REGISTRY } from '../widget-registry';
import { projectDrillRow } from '../drill-rows';
import { DrilldownPanelComponent } from '../../shared/drilldown-panel.component';
import { DrilldownRequest } from '../../shared/drilldown.model';
import { WIDGET_DATA } from '../testing/widget-test-data';
// WO-2026-15 PC-1: project rows generated from the DTOs, Completion by the server's rule (apishape Pc1Fixtures).
import { pc1 } from '../../../../shared/testing/pc1-fixtures';

// WO-2026-15 PC-1: wherever one project is shown, Completion (the planned window passed in working days, from the
// server) is the bar and Actions done (the former progress figure) stands beside it; the averages and bands keep
// Actions done and say so.

type AnyWidget = DashboardWidget<unknown>;

function create(key: WidgetKey, data: unknown): ComponentFixture<AnyWidget> {
  const fixture = TestBed.createComponent(WIDGET_REGISTRY.get(key)!.component) as ComponentFixture<AnyWidget>;
  fixture.componentRef.setInput('state', { data, loading: false, failed: false } as WidgetState<unknown>);
  fixture.detectChanges();
  return fixture;
}
const clean = (n: Element | null | undefined) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();

describe('Project completion on the dashboards (WO-2026-15 PC-1)', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
  });

  /** Per table row: the Completion bar's width, its value and the Actions done cell. */
  function tableRows(f: ComponentFixture<AnyWidget>): { width: string; completion: string; actionsDone: string }[] {
    return [...(f.nativeElement as HTMLElement).querySelectorAll('tbody tr')].map(tr => {
      const cells = tr.querySelectorAll('td');
      return {
        width: (cells[2].querySelector('.pbar__fill') as HTMLElement).style.width,
        completion: clean(cells[2].querySelector('.pbar__val')),
        actionsDone: clean(cells[3]),
      };
    });
  }
  const headers = (f: ComponentFixture<AnyWidget>) =>
    [...(f.nativeElement as HTMLElement).querySelectorAll('thead th')].map(th => clean(th));

  const expected = [
    { width: '56.3%', completion: '56.3%', actionsDone: '12.5%' },   // time ahead of work
    { width: '15.6%', completion: '15.6%', actionsDone: '75%' },     // work ahead of time
    { width: '100%', completion: '100%', actionsDone: '100%' },      // Completed
  ];

  it('projects.attention: the Completion bar and an Actions done column', () => {
    const f = create('projects.attention', pc1().rowsData);
    expect(headers(f)).toEqual(['Project', 'Health', 'Completion', 'Actions done', 'Ends']);
    expect(tableRows(f)).toEqual(expected);
  });

  it('strategy.projects: the Completion bar and an Actions done column', () => {
    const f = create('strategy.projects', { projectRows: pc1().rowsData.projects });
    expect(headers(f)).toEqual(['Project', 'Health', 'Completion', 'Actions done']);
    expect(tableRows(f)).toEqual(expected);
  });

  it('projects.stats: the average is of actions done, and says so', () => {
    const f = create('projects.stats', WIDGET_DATA['projects.stats']);
    const text = clean(f.nativeElement);
    expect(text).toContain('Average actions done');
    expect(text).not.toMatch(/average progress/i);
  });

  it('projects.progress-bands: the bands are of actions done, and say so', () => {
    const f = create('projects.progress-bands', WIDGET_DATA['projects.progress-bands']);
    expect(clean(f.nativeElement)).toContain('Active and on-hold projects by share of actions done');
    expect(f.nativeElement.querySelector('canvas')!.getAttribute('aria-label')).toBe('Projects under way by share of actions done');
  });

  it('a project drill row: the bar is Completion, and its words name both figures', () => {
    const [timeAhead, workAhead] = pc1().rowsData.projects;
    const row = projectDrillRow(timeAhead);
    expect(row.progress).toBe(56.3);
    expect(row.progressLabel).toBe('Completion 56.3% · Actions done 12.5%');
    expect(projectDrillRow(workAhead).progressLabel).toBe('Completion 15.6% · Actions done 75%');
  });

  it('the drawer draws the Completion bar with its words, also for a screen reader', () => {
    const rows = pc1().rowsData.projects.map(projectDrillRow);
    const f = TestBed.createComponent(DrilldownPanelComponent);
    f.componentRef.setInput('request', { kind: 'rows', title: 'Projects', rows } as DrilldownRequest);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;

    const bars = [...el.querySelectorAll('.dd-bar')];
    expect(bars.map(b => b.getAttribute('aria-valuenow'))).toEqual(['56.3', '15.6', '100']);
    expect(bars.map(b => b.getAttribute('aria-label'))).toEqual([
      'Completion 56.3% · Actions done 12.5%', 'Completion 15.6% · Actions done 75%', 'Completion 100% · Actions done 100%',
    ]);
    expect([...el.querySelectorAll('.dd-row__figures')].map(s => clean(s))).toEqual([
      'Completion 56.3% · Actions done 12.5%', 'Completion 15.6% · Actions done 75%', 'Completion 100% · Actions done 100%',
    ]);
  });
});
