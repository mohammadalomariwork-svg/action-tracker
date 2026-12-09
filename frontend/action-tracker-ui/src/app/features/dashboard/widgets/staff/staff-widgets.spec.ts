import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Type } from '@angular/core';

import { StaffMember, StaffPerformanceData } from '../../../../models/dashboard-widget.model';
import { ActionDrill, DrilldownRequest, RowDrill } from '../../shared/drilldown.model';
import { DashboardWidget } from '../dashboard-widget';
import { StaffOnTimeRankingWidgetComponent } from './staff-on-time-ranking-widget.component';
import { StaffOverdueWidgetComponent } from './staff-overdue-widget.component';
import { StaffScorecardWidgetComponent } from './staff-scorecard-widget.component';
import { measureDrill, personDrill, utcDay } from './staff-drills';
import D5 from '../testing/api-fixtures-d5.json';
import { WIDGET_DATA } from '../testing/widget-test-data';
import { TeamActivityWidgetComponent } from './team-activity-widget.component';
import { TeamWorkloadWidgetComponent } from './team-workload-widget.component';

// WO-2026-11 D-5: the three staff-performance widgets, drawn from the JSON the API sends
// (api-fixtures-d5.json, generated from the DTOs).

const PERF = D5.staffPerformance as StaffPerformanceData;
const RANKING = D5.staffRanking as StaffPerformanceData;
const widget = { dashboardId: 'D1', widgetId: 'W5' };

describe('Staff-performance widgets (WO-2026-11 D-5)', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideRouter([])] }));

  function draw<T>(type: Type<DashboardWidget<T>>, data: unknown, settings: Record<string, number> = {}): {
    f: ComponentFixture<DashboardWidget<T>>; el: HTMLElement; drills: DrilldownRequest[];
  } {
    const f = TestBed.createComponent(type);
    f.componentRef.setInput('state', { data, loading: false, failed: false });
    f.componentRef.setInput('settings', settings);
    f.componentRef.setInput('widgetRef', widget);
    const drills: DrilldownRequest[] = [];
    f.componentInstance.drill.subscribe(d => drills.push(d as DrilldownRequest));
    f.detectChanges();
    return { f, el: f.nativeElement, drills };
  }
  const norm = (s: string | null | undefined) => (s ?? '').replace(/\s+/g, ' ').trim();

  it('the ranking keeps the server\'s order, shows each on-time % and opens a person\'s figures', () => {
    const { el, drills } = draw(StaffOnTimeRankingWidgetComponent, RANKING);
    const rows = [...el.querySelectorAll('.rb-row')];
    expect(rows.map(r => norm(r.querySelector('.rb-label')!.textContent))).toEqual(['Hessa Al Mansoori', 'Omar Haddad']);
    expect(rows.map(r => norm(r.querySelector('.rb-total')!.textContent))).toEqual(['75%', '50%']);
    expect(rows.map(r => norm(r.querySelector('.rb-sub')!.textContent))).toEqual(['3 of 4 on time', '1 of 2 on time']);

    (rows[0] as HTMLButtonElement).click();
    const person = drills[0] as RowDrill;
    expect(person).toEqual(jasmine.objectContaining({ kind: 'rows', title: 'Hessa Al Mansoori', widget }));
    expect(person.rows.map(r => [r.title, r.meta, r.next?.label ?? null])).toEqual([
      ['Assigned in the period', '6', '6 action items'],
      ['Completed in the period', '5', '5 action items'],
      ['Completed on time', '3', '3 action items'],
      ['Completed late', '1', '1 action item'],
      [`Completed before ${utcDay(PERF.actualDatesReliableFrom)} — not judged`, '1', '1 action item'],
      ['Overdue now', '2', '2 action items'],
      ['Open workload', '4', '4 action items'],
    ]);
    const onTime = person.rows[2].next!.request as ActionDrill;
    expect(onTime).toEqual(jasmine.objectContaining({ measure: 'onTime', groupByStatus: true, filter: { assigneeId: 'u-17' } }));
    expect((person.rows[5].next!.request as ActionDrill).filter).toEqual({ assigneeId: 'u-17', overdueOnly: true });
    expect((person.rows[6].next!.request as ActionDrill).filter).toEqual({ assigneeId: 'u-17', openOnly: true });
  });

  it('says what the figures cover, and how many completions were left out of on time and why, with their list', () => {
    const { el, drills } = draw(StaffOnTimeRankingWidgetComponent, RANKING);
    const note = norm(el.querySelector('app-staff-period-note')!.textContent);
    expect(note).toContain(`Last 90 days (${utcDay(PERF.periodStart)} – ${utcDay(PERF.periodEnd)})`);
    expect(note).toContain('Only the action items this dashboard shows you are counted');
    expect(note).toContain(`2 completions in this period ended before ${utcDay(PERF.actualDatesReliableFrom)}`);
    expect(note).toContain('left out of on time, late and on-time %');
    expect(note).toContain('1 done item has no actual end date');
    const shows = [...el.querySelectorAll<HTMLButtonElement>('.sp-note__show')];
    shows[0].click();
    shows[1].click();
    expect(drills.map(d => [(d as ActionDrill).measure, (d as ActionDrill).filter])).toEqual([['notJudged', {}], ['noActualEnd', {}]]);
    expect(drills.every(d => d.widget === widget)).toBeTrue();
  });

  it('says nothing about left-out completions when there are none', () => {
    const { el } = draw(StaffOnTimeRankingWidgetComponent, { ...RANKING, notJudgedItems: 0, noActualEndItems: 0 });
    expect(el.querySelectorAll('.sp-note__warn').length).toBe(0);
    expect(norm(el.textContent)).not.toContain('left out');
  });

  it('the ranking says when no completion was judged in the period', () => {
    const { el } = draw(StaffOnTimeRankingWidgetComponent, { ...RANKING, people: [] });
    expect(norm(el.querySelector('.rb-empty')!.textContent)).toBe('No completion was judged in the last 90 days.');
  });

  it('overdue by person: most first, the oldest named, a person opens their overdue items by status', () => {
    const { el, drills } = draw(StaffOverdueWidgetComponent, D5.staffOverdue, { topN: 2 });
    const rows = [...el.querySelectorAll<HTMLButtonElement>('.rb-row')];
    expect(rows.map(r => norm(r.querySelector('.rb-label')!.textContent))).toEqual(['Omar Haddad', 'Hessa Al Mansoori']);
    expect(rows.map(r => norm(r.querySelector('.rb-total')!.textContent))).toEqual(['3', '2']);
    expect(norm(rows[0].querySelector('.rb-sub')!.textContent)).toBe('the oldest 30 days late');
    expect(norm(el.querySelector('.rb-toggle')!.textContent)).toContain('Show all 3');
    rows[0].click();
    expect(drills[0]).toEqual(jasmine.objectContaining({
      kind: 'actions', filter: { assigneeId: 'u-21', overdueOnly: true }, groupByStatus: true, widget }));
  });

  it('the scorecard: every count opens its items, a zero is plain text, a name opens all of the person\'s figures', () => {
    const { el, drills } = draw(StaffScorecardWidgetComponent, PERF, { topN: 3 });
    const heads = [...el.querySelectorAll('thead th')].map(t => norm(t.textContent));
    expect(heads).toEqual(['Person', 'Assigned', 'Completed', 'On time', 'Late', 'Overdue', 'Open', 'On-time %', 'Avg days late']);
    const body = [...el.querySelectorAll('tbody tr')];
    expect(body.length).toBe(3);   // topN, then "Show all 4"
    expect(body.map(r => [...r.querySelectorAll('th, td')].map(c => norm(c.textContent)))).toEqual([
      ['Omar Haddad', '4', '2', '1', '1', '3', '5', '50%', '2'],
      ['Hessa Al Mansoori', '6', '5', '3', '1', '2', '4', '75%', '4'],
      ['Ravi Menon', '0', '0', '0', '0', '1', '1', '—', '—'],
    ]);
    expect(body[2].querySelectorAll('.sc-count').length).toBe(2);
    expect(body[2].querySelectorAll('.sc-zero').length).toBe(4);

    const hessa = body[1];
    const onTime = [...hessa.querySelectorAll<HTMLButtonElement>('.sc-count')].find(b => b.getAttribute('aria-label')!.includes('on time'))!;
    expect(onTime.getAttribute('aria-label')).toBe('3 completed on time — Hessa Al Mansoori');
    onTime.click();
    hessa.querySelector<HTMLButtonElement>('.sc-name')!.click();
    const member = PERF.people.find(p => p.userId === 'u-17') as StaffMember;
    expect(drills[0]).toEqual({ ...measureDrill('onTime', PERF, member), widget });
    expect(drills[1]).toEqual({ ...personDrill(member, PERF), widget });

  });

  it('the scorecard shows everyone after "Show all" and says when there is no one', () => {
    const { f, el } = draw(StaffScorecardWidgetComponent, PERF, { topN: 1 });
    el.querySelector<HTMLButtonElement>('.sc-toggle')!.click();
    f.detectChanges();
    expect(el.querySelectorAll('tbody tr').length).toBe(4);
    const empty = draw(StaffScorecardWidgetComponent, { ...PERF, people: [] });
    expect(norm(empty.el.querySelector('.panel-empty')!.textContent)).toBe('No one has action items in this period or open now.');
  });

  it('Team activity and Workload open a person\'s items grouped by status (decision 4), on the widget\'s route', () => {
    for (const type of [TeamActivityWidgetComponent, TeamWorkloadWidgetComponent] as Type<DashboardWidget<unknown>>[]) {
      const { el, drills } = draw(type, WIDGET_DATA['staff.team-activity']);
      el.querySelector<HTMLButtonElement>('.rb-row')!.click();
      expect(drills[0]).toEqual(jasmine.objectContaining({ kind: 'actions', filter: { assigneeId: 'U0' }, groupByStatus: true, widget }));
    }
  });

  it('a person\'s figure that is 0 leads nowhere; the not-judged figure is left out when no day is set', () => {
    const ravi = PERF.people.find(p => p.userId === 'u-40') as StaffMember;
    const level = personDrill(ravi, PERF);
    expect(level.rows.filter(r => r.next).map(r => r.title)).toEqual(['Overdue now', 'Open workload']);
    const noDay = personDrill(ravi, { ...PERF, actualDatesReliableFrom: null });
    expect(noDay.rows.some(r => r.title.includes('not judged'))).toBeFalse();
  });
});
