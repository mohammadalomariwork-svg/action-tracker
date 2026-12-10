import {
  ArrowPath, BarGeometry, GanttScale, HeaderTick, PeriodBand, ZOOM_PX_PER_DAY, arrowPath, barGeometry, headerTicks,
  periodBands, shortDayLabel, toDay, todayPosition,
} from '../../../projects/components/project-gantt/gantt-layout.util';
import { slackLabel } from '../../../../shared/utils/project-dependency.util';
import {
  RoadmapDependency, RoadmapDependencyEnd, RoadmapFinding, RoadmapMilestoneMark, RoadmapPeriod, RoadmapRow, RoadmapZoom,
} from '../../../../models/roadmap-widget.model';
import { PortfolioMilestoneRef, PortfolioProjectRef } from '../../../../models/portfolio-widget.model';
import { PlanningPeriodKind } from '../../../../models/planning-period.model';
import { clipped, monthScale } from '../department/department-view-parts';
import { plural } from '../portfolio/portfolio-parts';

// WO-2026-12 W-5: what the roadmap widgets share — the roadmap's scale, header, bars, marks, period bands and arrows, all
// from the project Gantt's layout helper (`gantt-layout.util`: `barGeometry`, `headerTicks`, `periodBands`, `arrowPath`,
// `todayPosition`; no date-to-pixel maths of its own), and the watch-list's sentences, composed here from the server's
// structured findings. Pure functions, so their specs need no component.

// ── Scale and header ─────────────────────────────────────────────────────────

/**
 * The Gantt scale of exactly the server's months (`rangeFrom` … `rangeTo`) for a zoom. Month: months over weeks (the
 * Gantt's month zoom); quarter: quarters over months (W-2's chart); year: years over quarters (built from the quarter
 * zoom's bands by {@link roadmapTicks}).
 */
export function roadmapScale(zoom: RoadmapZoom, from: string, to: string): GanttScale {
  const quarter = monthScale(from, to);
  if (zoom !== 'month') return quarter;
  const pxPerDay = ZOOM_PX_PER_DAY.month;
  return { ...quarter, zoom: 'month', pxPerDay, width: quarter.days * pxPerDay };
}

/** The two header rows for the zoom: the Gantt's `headerTicks`, the year zoom grouping its quarters into years. */
export function roadmapTicks(zoom: RoadmapZoom, scale: GanttScale): { top: HeaderTick[]; bottom: HeaderTick[] } {
  const ticks = headerTicks(scale);
  if (zoom !== 'year') return ticks;
  const quarters = ticks.top;
  const years: HeaderTick[] = [];
  for (const q of quarters) {
    const year = q.label.slice(q.label.lastIndexOf(' ') + 1);
    const last = years[years.length - 1];
    if (last && last.label === year) last.width += q.width;
    else years.push({ label: year, title: `Year ${year}`, left: q.left, width: q.width });
  }
  return { top: years, bottom: quarters.map(q => ({ ...q, label: q.label.split(' ')[0] })) };
}

/**
 * Pixels per day under which the track scrolls sideways inside the panel: a month zoom keeps about 120 px per month, a
 * quarter zoom about 45; a year zoom always fits the panel.
 */
const TRACK_PX_PER_DAY: Readonly<Record<RoadmapZoom, number>> = { month: 4, quarter: 1.5, year: 0 };

/** The track's smallest width in px for the zoom (0 = the panel's width). */
export function trackMinWidth(zoom: RoadmapZoom, scale: GanttScale): number {
  return Math.round(scale.days * TRACK_PX_PER_DAY[zoom]);
}

/** The today line (percent of the track) or null outside the months drawn. */
export function todayLine(scale: GanttScale, asOf: string | null | undefined): number | null {
  return todayPosition(scale, toDay(asOf));
}

// ── Bars and marks ───────────────────────────────────────────────────────────

/** A gate or key milestone at its planned due day: the middle of that day's column. */
export interface MarkAt {
  mark: RoadmapMilestoneMark;
  left: number;
  title: string;
}

export interface RoadmapBar {
  /** The planned span, cut to the months drawn; null when no day of it is inside. */
  bar: BarGeometry | null;
  /** Actions done (AM-11): that share of the whole bar's length from its start, cut like the bar; null at 0 %. */
  fill: BarGeometry | null;
  baseline: BarGeometry | null;
  cutStart: boolean;
  cutEnd: boolean;
  marks: MarkAt[];
}

/** "Gate", "Key milestone" or "Gate and key milestone". */
export function markKind(m: { isGate: boolean; isKeyMilestone: boolean }): string {
  return m.isGate && m.isKeyMilestone ? 'Gate and key milestone' : m.isGate ? 'Gate' : 'Key milestone';
}

/** One project's bar, fill, baseline and marks on the scale, through the Gantt's `barGeometry`. */
export function roadmapBar(scale: GanttScale, row: RoadmapRow): RoadmapBar {
  const raw = barGeometry(scale, row.plannedStartDate, row.plannedEndDate);
  const done = Math.min(100, Math.max(0, row.project.actionsDone ?? 0));
  const fillRaw = raw && done > 0 ? { left: raw.left, width: raw.width * done / 100 } : null;
  const marks: MarkAt[] = [];
  for (const m of row.milestones) {
    const g = barGeometry(scale, m.plannedDueDate, m.plannedDueDate);
    if (!g) continue;
    const left = g.left + g.width / 2;
    if (left < 0 || left > 100) continue;
    const day = toDay(m.plannedDueDate);
    const forecast = m.forecastLabel ? ` · ${m.forecastLabel}` : '';
    marks.push({ mark: m, left, title: `${markKind(m)} ${m.code} ${m.name}, due ${day ? shortDayLabel(day) : ''}${forecast}` });
  }
  return {
    bar: clipped(raw),
    fill: clipped(fillRaw),
    baseline: row.hasBaseline && row.baselineEndDate ? clipped(barGeometry(scale, row.baselineStartDate, row.baselineEndDate)) : null,
    cutStart: !!raw && raw.left < 0,
    cutEnd: !!raw && raw.left + raw.width > 100,
    marks,
  };
}

// ── Planning periods ─────────────────────────────────────────────────────────

export interface RoadmapPeriodBand extends PeriodBand {
  id: string;
  kind: PlanningPeriodKind;
}

/** One band per period inside the months drawn, cut to them (the Gantt's `periodBands`), with its kind. */
export function roadmapPeriodBands(scale: GanttScale, periods: readonly RoadmapPeriod[]): RoadmapPeriodBand[] {
  return periods.flatMap(p => periodBands(scale, [p]).map(b => ({
    ...b, id: p.id, kind: p.kind, title: `${p.kind === 'freeze' ? 'Freeze' : 'Information'} period ${b.title}`,
  })));
}

// ── Dependencies ─────────────────────────────────────────────────────────────

/** "PRJ-2031-004 Campus network" or "PRJ-2031-004 MS-002 Design signed off". */
export function endWords(e: RoadmapDependencyEnd): string {
  return e.milestoneCode ? `${e.projectCode} ${e.milestoneCode} ${e.milestoneName ?? ''}`.trim() : `${e.projectCode} ${e.projectName}`;
}

/** The arrow's stops: from the predecessor's finishing day to the successor's starting day (the Gantt's `arrowPath`). */
export function dependencyPath(scale: GanttScale, d: RoadmapDependency): ArrowPath | null {
  return arrowPath(scale, d.predecessor.date, d.successor.date);
}

/** A dependency of one project in words (the arrows are pictures): what it needs and what needs it, with the slack. */
export function dependencyWords(projectId: string, d: RoadmapDependency): string {
  const slack = slackLabel(d.slackWorkingDays, d.isConflict);
  const finish = (e: RoadmapDependencyEnd) => {
    const day = toDay(e.date);
    return day ? shortDayLabel(day) : '';
  };
  if (d.predecessor.projectId === projectId && d.successor.projectId === projectId) {
    return `${endWords(d.successor)} needs ${endWords(d.predecessor)} (finishes ${finish(d.predecessor)}): ${slack}`;
  }
  return d.successor.projectId === projectId
    ? `Needs ${endWords(d.predecessor)} (finishes ${finish(d.predecessor)}): ${slack}`
    : `Needed by ${endWords(d.successor)} (starts ${finish(d.successor)}): ${slack}`;
}

// ── Watch-list ───────────────────────────────────────────────────────────────

/** A piece of a finding's sentence: text, or a record named by the finding (a button). */
export type FindingPart =
  | { text: string }
  | { project: PortfolioProjectRef }
  | { milestones: PortfolioMilestoneRef[]; label: string };

export const RULE_LABEL: Readonly<Record<string, string>> = {
  peakMonth: 'Peak month',
  tightDependency: 'Tight dependency',
  gateCluster: 'Gate cluster',
  departmentLoad: 'Department load',
  gateInFreeze: 'Gate in a freeze',
};

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

function monthWords(iso: string | null | undefined): string {
  const day = toDay(iso);
  if (!day) return '';
  return `${MONTHS[Number(day.slice(5, 7)) - 1]} ${day.slice(0, 4)}`;
}

/** "Mar 2031" (a month's first day). */
export function monthName(iso: string | null | undefined): string {
  const day = toDay(iso);
  return day ? `${MONTHS[Number(day.slice(5, 7)) - 1].slice(0, 3)} ${day.slice(0, 4)}` : '';
}

function dayWords(iso: string | null | undefined): string {
  const day = toDay(iso);
  return day ? shortDayLabel(day) : '';
}

function quarterWords(iso: string | null | undefined): string {
  const day = toDay(iso);
  if (!day) return '';
  return `Q${Math.floor((Number(day.slice(5, 7)) - 1) / 3) + 1} ${day.slice(0, 4)}`;
}

/** The department the finding is about, or the office when it has no departments. */
function whereWords(f: RoadmapFinding, office: string | null | undefined): string {
  return f.departmentName ?? office ?? 'The office';
}

function list<T>(items: readonly T[], part: (item: T) => FindingPart): FindingPart[] {
  const out: FindingPart[] = [];
  items.forEach((item, i) => {
    if (i > 0) out.push({ text: i === items.length - 1 ? ' and ' : ', ' });
    out.push(part(item));
  });
  return out;
}

/**
 * The sentence of a finding, from its rule's template: the figures, days and department are the server's, the projects
 * named are buttons (the project target), the milestones one button (their list). `office` names the office when the
 * finding has no department.
 */
export function findingParts(f: RoadmapFinding, office?: string | null): FindingPart[] {
  const where = whereWords(f, office);
  const milestones = (label: string): FindingPart => ({ milestones: f.milestones, label });
  switch (f.rule) {
    case 'peakMonth': {
      const parts: FindingPart[] = [
        { text: `${where}: ` }, milestones(plural(f.count ?? f.milestones.length, 'gate or key milestone', 'gates and key milestones')),
        { text: ` due in ${monthWords(f.from)}, above the load threshold of ${f.limit ?? 0}` },
      ];
      if (f.period) parts.push({ text: `, just before the freeze period ${f.period.name} (from ${dayWords(f.period.startDate)})` });
      parts.push({ text: '.' });
      return parts;
    }
    case 'tightDependency': {
      const d = f.dependency;
      if (!d) return [{ text: 'A dependency is tight.' }];
      const pred = f.projects.find(p => p.id === d.predecessor.projectId);
      const succ = f.projects.find(p => p.id === d.successor.projectId);
      const end = (e: RoadmapDependencyEnd, p: PortfolioProjectRef | undefined): FindingPart[] => {
        const head: FindingPart[] = p ? [{ project: p }] : [{ text: `${e.projectCode} ${e.projectName}` }];
        return e.milestoneCode ? [...head, { text: ` (${[e.milestoneCode, e.milestoneName].filter(Boolean).join(' ')})` }] : head;
      };
      const slack = slackLabel(d.slackWorkingDays, d.isConflict);
      return [
        ...end(d.successor, succ), { text: ` starts ${dayWords(d.successor.date)} and needs ` }, ...end(d.predecessor, pred),
        { text: ` to finish first (${dayWords(d.predecessor.date)}) — ` },
        { text: d.isConflict
          ? `${slack.charAt(0).toLowerCase()}${slack.slice(1)}.`
          : `${d.slackWorkingDays === 0 ? 'no slack' : `only ${slack}`} (fewer than ${plural(f.limit ?? 0, 'working day')}).` },
      ];
    }
    case 'gateCluster':
      return [
        { text: `${where}: ` }, milestones(plural(f.count ?? f.milestones.length, 'gate')),
        { text: ` due within two weeks, ${dayWords(f.from)} – ${dayWords(f.to)}, across ` },
        ...list(f.projects, p => ({ project: p })), { text: '.' },
      ];
    case 'departmentLoad':
      return [
        { text: `${where}: ${plural(f.count ?? f.projects.length, 'active project')} planned under way in ${quarterWords(f.from)}, more than ${f.limit ?? 0} — ` },
        ...list(f.projects, p => ({ project: p })), { text: '.' },
      ];
    case 'gateInFreeze': {
      const m = f.milestones[0];
      const p = f.projects[0];
      return [
        ...(p ? [{ project: p } as FindingPart, { text: ': ' }] : []),
        milestones(m ? `${m.code} ${m.name}` : 'a gate'),
        { text: ` is due ${dayWords(f.date)}, inside the freeze period ${f.period?.name ?? ''}`.trimEnd() + ` (${dayWords(f.from)} – ${dayWords(f.to)}).` },
      ];
    }
    default:
      return [{ text: 'A finding of a rule this screen does not know.' }];
  }
}

/** The whole sentence as text (a screen reader's label, the specs). */
export function findingText(f: RoadmapFinding, office?: string | null): string {
  return findingParts(f, office).map(p => 'text' in p ? p.text : 'project' in p ? `${p.project.code} ${p.project.name}` : p.label).join('');
}
