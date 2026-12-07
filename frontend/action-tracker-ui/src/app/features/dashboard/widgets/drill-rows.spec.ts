import { StrategyKpiRow, StrategyObjectiveRow } from '../../../core/models/dashboard-analytics.model';
import { ActionDrill, MilestonesDrill, KpiDrill, RowDrill } from '../shared/drilldown.model';
import { kpiDrillRow, milestoneDrillRow, objectiveDrillRow, objectiveKpisDrill, projectDrillRow } from './drill-rows';
import { STRATEGY, PROJECTS, projectRow } from './testing/widget-test-data';

// WO-2026-11 D-5: each row's way down names the number of rows the level below lists.
describe('Drill-down rows lead a level down (WO-2026-11 D-5)', () => {
  it('a project leads to its milestones, as many as its row counts; none when it has none', () => {
    const row = projectDrillRow(projectRow(1, { milestonesTotal: 3 }));
    expect(row.link).toEqual(['/projects', 'P1']);
    expect(row.next!.label).toBe('3 milestones');
    expect(row.next!.request).toEqual(jasmine.objectContaining({ kind: 'milestones', projectId: 'P1' }) as unknown as MilestonesDrill);
    expect(projectDrillRow(projectRow(2, { milestonesTotal: 1 })).next!.label).toBe('1 milestone');
    expect(projectDrillRow(projectRow(3, { milestonesTotal: 0 })).next).toBeUndefined();
  });

  it('a milestone leads to its action items in the widget\'s list', () => {
    const m = PROJECTS.milestones[0];
    const next = milestoneDrillRow(m).next!;
    expect(next.label).toBe('Action items');
    expect((next.request as ActionDrill).filter).toEqual({ projectId: m.projectId, milestoneId: m.id });
  });

  it('a KPI leads to the targets and actuals its row counted; none when it counted none', () => {
    const k = { ...STRATEGY.kpiRows[0], targetCount: 4, actualCount: 1 } as StrategyKpiRow;
    const row = kpiDrillRow(k);
    expect(row.next!.label).toBe('4 targets · 1 actual');
    expect(row.next!.request).toEqual(jasmine.objectContaining({ kind: 'kpi', kpiId: k.id }) as unknown as KpiDrill);
    expect(kpiDrillRow({ ...k, targetCount: 0, actualCount: 0 }).next).toBeUndefined();
  });

  it('an objective leads to its KPIs — its kpiCount of them — with its own page in the header, not as a row', () => {
    const o = { ...STRATEGY.objectiveRows[0], kpiCount: 2 } as StrategyObjectiveRow;
    const kpis = [
      { ...STRATEGY.kpiRows[0], id: 'K-a', objectiveId: o.id },
      { ...STRATEGY.kpiRows[1], id: 'K-b', objectiveId: o.id },
      { ...STRATEGY.kpiRows[2], id: 'K-c', objectiveId: 'another' },
    ] as StrategyKpiRow[];
    const row = objectiveDrillRow(o, kpis);
    expect(row.next!.label).toBe('2 KPIs');
    const level = row.next!.request as RowDrill;
    expect(level.rows.length).toBe(o.kpiCount);
    expect(level.headerLink).toEqual({ label: 'Open this objective', link: ['/strategy', 'objectives', o.id] });
    expect(level.rows.some(r => r.title === 'Open this objective')).toBeFalse();
    expect(objectiveKpisDrill(o, kpis)).toEqual(level);
    expect(objectiveDrillRow(o).next).withContext('without the KPI rows there is no level').toBeUndefined();
  });
});
