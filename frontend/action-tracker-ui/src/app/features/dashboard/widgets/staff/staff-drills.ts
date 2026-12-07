import { StaffMeasure, StaffMember, StaffPerformanceData } from '../../../../models/dashboard-widget.model';
import { ActionDrill, DrillNext, DrillRow, RowDrill } from '../../shared/drilldown.model';
import { pct } from '../../shared/chart-theme';

// Drill-downs of the staff-performance widgets (WO-2026-11 D-5). Every list comes from the
// widget's scoped route — the measure's rule and the widget's stored period are the server's
// (StaffPerformanceRules), so a list always holds exactly the items its figure counted.

/** A calendar day the API sent as UTC midnight, shown without the browser's time zone moving it. */
export function utcDay(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
}

/** "Last 90 days (8 Sep 2026 – 6 Dec 2026)". */
export function periodText(d: Pick<StaffPerformanceData, 'periodDays' | 'periodStart' | 'periodEnd'>): string {
  return `Last ${d.periodDays} days (${utcDay(d.periodStart)} – ${utcDay(d.periodEnd)})`;
}

export const SCOPE_NOTE =
  'Only the action items this dashboard shows you are counted; an item with several assignees counts for each of them.';

/** Why some completions are neither on time nor late. */
export function notJudgedNote(d: StaffPerformanceData): string {
  const n = d.notJudgedItems;
  return `${n} completion${n === 1 ? '' : 's'} in this period ended before ${utcDay(d.actualDatesReliableFrom)}: `
    + `counted as completed, but left out of on time, late and on-time %. Their actual end dates were filled in `
    + `from the last edit when actual dates were introduced, not recorded when the work was finished.`;
}

export function noActualEndNote(n: number): string {
  return `${n} done item${n === 1 ? ' has' : 's have'} no actual end date, so ${n === 1 ? 'it is' : 'they are'} in no period's figures.`;
}

/** The label of each figure of a person, as the scorecard heads its columns. */
export function measureLabel(measure: StaffMeasure, d?: Pick<StaffPerformanceData, 'actualDatesReliableFrom'>): string {
  switch (measure) {
    case 'assigned':    return 'Assigned in the period';
    case 'completed':   return 'Completed in the period';
    case 'onTime':      return 'Completed on time';
    case 'late':        return 'Completed late';
    case 'notJudged':   return `Completed before ${utcDay(d?.actualDatesReliableFrom)} — not judged`;
    case 'noActualEnd': return 'Done without an actual end date';
  }
}

/** One staff figure's items, grouped by status. `member` null = everyone the widget counts. */
export function measureDrill(measure: StaffMeasure, d: StaffPerformanceData, member: StaffMember | null): ActionDrill {
  return {
    kind: 'actions', scope: 'all',
    title: member ? `${member.userName} — ${measureLabel(measure, d)}` : measureLabel(measure, d),
    subtitle: measure === 'noActualEnd' ? 'In no period' : periodText(d),
    filter: member ? { assigneeId: member.userId } : {},
    measure, groupByStatus: true,
  };
}

/** A person's overdue items today, grouped by status. */
export function overdueDrill(member: StaffMember): ActionDrill {
  return {
    kind: 'actions', scope: 'all', title: `${member.userName} — Overdue now`,
    subtitle: 'Open and past the planned end', filter: { assigneeId: member.userId, overdueOnly: true }, groupByStatus: true,
  };
}

/** A person's open items today, grouped by status. */
export function openDrill(member: StaffMember): ActionDrill {
  return {
    kind: 'actions', scope: 'all', title: `${member.userName} — Open workload`,
    subtitle: 'To do, in progress, in review or overdue', filter: { assigneeId: member.userId, openOnly: true }, groupByStatus: true,
  };
}

function figureRow(title: string, count: number, next: ActionDrill, tone: DrillRow['metaTone'] = 'neutral', subtitle?: string): DrillRow {
  const link: DrillNext | undefined = count > 0
    ? { label: `${count} action item${count === 1 ? '' : 's'}`, request: next }
    : undefined;
  return { title, subtitle, meta: String(count), metaTone: count > 0 ? tone : 'neutral', link: null, next: link };
}

/**
 * A person's figures (the ranking's and the scorecard's person level): each one leads to its
 * items, and lists as many as it says. Overdue and open are figures of today, not of the period.
 */
export function personDrill(member: StaffMember, d: StaffPerformanceData): RowDrill {
  const rows: DrillRow[] = [
    figureRow(measureLabel('assigned'), member.assigned, measureDrill('assigned', d, member), 'neutral',
      'Planned end in the period; deferred and cancelled items left out'),
    figureRow(measureLabel('completed'), member.completed, measureDrill('completed', d, member), 'neutral',
      'Done, with an actual end in the period'),
    figureRow(measureLabel('onTime'), member.onTime, measureDrill('onTime', d, member), 'good',
      member.onTimeRate != null ? `${pct(member.onTimeRate)} of the completions judged` : 'Actual end not after the planned end'),
    figureRow(measureLabel('late'), member.late, measureDrill('late', d, member), 'bad',
      member.avgDaysLate != null ? `${member.avgDaysLate} days late on average` : 'Actual end after the planned end'),
  ];
  if (d.actualDatesReliableFrom)
    rows.push(figureRow(measureLabel('notJudged', d), member.notJudged, measureDrill('notJudged', d, member), 'neutral',
      'Actual end filled in from the last edit, not recorded'));
  rows.push(
    figureRow('Overdue now', member.overdue, overdueDrill(member), 'bad',
      member.maxDaysOverdue ? `The oldest is ${member.maxDaysOverdue} day${member.maxDaysOverdue === 1 ? '' : 's'} past its planned end` : undefined),
    figureRow('Open workload', member.open, openDrill(member), 'neutral', 'Still to be done'),
  );
  return { kind: 'rows', title: member.userName, subtitle: periodText(d), rows };
}
