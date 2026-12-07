import { ActionItemSubItem } from '../../../models/action-item-sub-item.model';
import { DrillMilestoneRow, KpiActualRow, KpiTargetRow } from '../../../models/dashboard-widget.model';
import { KpiDirection } from '../../../models/kpi-actual.model';
import { DrillNext, DrillRow } from '../shared/drilldown.model';
import { pct } from '../shared/chart-theme';
import { kpiTone } from './drill-rows';

// Rows of the drill-down levels the server lists (WO-2026-11 D-5): a project's milestones,
// an item's sub-items, a KPI's targets and actuals. The last level always leads to the
// record's own page; a sub-item has none, so it leads to its item's page, where it lives.

const day = (iso: string) =>
  new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });

const plural = (n: number, one: string, many = `${one}s`) => `${n} ${n === 1 ? one : many}`;

/** A milestone of the milestones level; it leads down to its action items (`actionCount` = their number). */
export function milestoneLevelRow(m: DrillMilestoneRow, projectName: string): DrillRow {
  return {
    code: m.code,
    title: m.name,
    subtitle: m.isGeneral ? `${projectName} · General milestone` : projectName,
    badge: m.isLate ? 'Late' : m.statusLabel,
    badgeTone: m.isLate ? 'bad' : 'brand',
    meta: `Due ${day(m.plannedDueDate)}`,
    metaTone: m.isLate ? 'bad' : 'neutral',
    progress: m.completion,
    link: ['/projects', m.projectId, 'milestones', m.id],
    next: m.actionCount > 0 ? milestoneItemsNext(m.projectId, m.id, m.name, m.actionCount) : undefined,
  };
}

/** A milestone's action items (the list of the widget's scope); `count` known = it is in the label. */
export function milestoneItemsNext(projectId: string, milestoneId: string, name: string, count?: number): DrillNext {
  return {
    label: count == null ? 'Action items' : plural(count, 'action item'),
    request: { kind: 'actions', scope: 'all', title: name, subtitle: 'Action items of this milestone', filter: { projectId, milestoneId } },
  };
}

/** A project's milestones (the level counts live milestones that are not Cancelled, as the project row does). */
export function projectMilestonesNext(projectId: string, name: string, count?: number): DrillNext {
  return {
    label: count == null ? 'Milestones' : plural(count, 'milestone'),
    request: { kind: 'milestones', projectId, title: name, subtitle: 'Milestones (not cancelled)' },
  };
}

export function subItemRow(s: ActionItemSubItem): DrillRow {
  const who = s.assignees.map(a => a.fullName).join(', ');
  return {
    title: s.title,
    subtitle: [who || 'Unassigned', `Ends ${day(s.endDate)}`].join(' · '),
    badge: s.isDone ? 'Done' : 'Open',
    badgeTone: s.isDone ? 'good' : 'neutral',
    link: ['/actions', s.actionItemId, 'view'],
  };
}

const DIRECTION: Record<KpiDirection, string> = {
  higherIsBetter: 'Higher is better',
  lowerIsBetter:  'Lower is better',
  onTarget:       'On target',
};

export function kpiTargetRow(t: KpiTargetRow, kpiId: string, unit?: string | null): DrillRow {
  const month = new Date(t.year, t.month - 1, 1).toLocaleDateString(undefined, { month: 'long', year: 'numeric' });
  return {
    title: month,
    subtitle: DIRECTION[t.direction] ?? t.direction,
    meta: `Target ${t.target}${unit ? ' ' + unit : ''}`,
    link: ['/admin/kpis', kpiId, 'targets'],
  };
}

export function kpiActualRow(a: KpiActualRow, kpiId: string, unit?: string | null): DrillRow {
  const period = a.periodType === 'quarter' ? `Q${a.periodIndex} ${a.year}`
    : a.periodType === 'semiAnnual' ? `H${a.periodIndex} ${a.year}` : `${a.year}`;
  const u = unit ? ' ' + unit : '';
  return {
    title: period,
    subtitle: `Actual ${a.actualValue}${u} · target ${a.target}${u}`,
    badge: a.healthLabel,
    badgeTone: kpiTone(a.health),
    meta: `${pct(a.achievement)} of target`,
    metaTone: kpiTone(a.health),
    link: ['/admin/kpis', kpiId, 'targets', a.kpiTargetId, 'actuals'],
  };
}

/** A KPI's targets and actuals; the level lists exactly the ones the KPI row counted. */
export function kpiMeasuresNext(kpiId: string, name: string, targets: number, actuals: number): DrillNext {
  return {
    label: `${plural(targets, 'target')} · ${plural(actuals, 'actual')}`,
    request: { kind: 'kpi', kpiId, title: name, subtitle: 'Targets with a value and approved actuals of the year' },
  };
}
