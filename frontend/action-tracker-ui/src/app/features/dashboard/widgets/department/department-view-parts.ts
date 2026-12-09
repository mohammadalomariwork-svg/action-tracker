import {
  BarGeometry, GanttScale, ZOOM_PX_PER_DAY, barGeometry, headerTicks, todayPosition, toDay,
} from '../../../projects/components/project-gantt/gantt-layout.util';
import { addDays, toDayNumber } from '../../../../shared/utils/work-calendar.util';
import {
  BaselineForecastRow, ProjectTableData, ProjectTableColumn,
} from '../../../../models/department-view-widget.model';
import { PortfolioWidgetFrame } from '../../../../models/portfolio-widget.model';
import { ActionDrill } from '../../shared/drilldown.model';
import { officeActionsDrill } from '../portfolio/portfolio-parts';

// WO-2026-12 W-2: what the department view widgets share — the table's Excel rows, the baseline-vs-forecast chart's
// geometry (the project Gantt's layout helper: its scale, bars, today line and header bands; no date-to-pixel maths of
// its own) and the office actions list's drill-down. Pure functions, so their specs need no component.

/** "+12" behind, "−3" ahead, "0" on the baseline, "—" without one. */
export function signedDays(days: number | null | undefined): string {
  if (days == null) return '—';
  return days > 0 ? `+${days}` : days < 0 ? `−${Math.abs(days)}` : '0';
}

// ── portfolio.project-table: the Excel export ───────────────────────────────

type Cell = string | number;

const SHEET_COLUMNS: Readonly<Record<ProjectTableColumn, readonly string[]>> = {
  department: ['Department'],
  type: ['Type'],
  status: ['Status'],
  rag: ['RAG'],
  pm: ['Project manager'],
  doneVsPlan: ['Actions done %', 'Plan %'],
  completion: ['Completion %'],
  nextMilestone: ['Next milestone', 'Next milestone due'],
  due: ['Planned end'],
  variance: ['Variance (working days)'],
  openActions: ['Open actions', 'Overdue actions'],
  lastUpdate: ['Last update', 'Stale'],
};

/** A file name without the characters Windows refuses. */
function fileSafe(text: string): string {
  return text.replace(/[\\/:*?"<>|]+/g, '-').replace(/\s+/g, ' ').trim();
}

/**
 * The export of `portfolio.project-table`: a header row and every row of the data (all pages) in the server's order,
 * code and project first, then the columns shown — the same rows and columns as the screen, values as numbers and
 * `yyyy-MM-dd` days. Texts stay text (aoa_to_sheet writes strings as strings, never as formulas).
 */
export function projectTableSheet(d: ProjectTableData): { rows: Cell[][]; fileName: string } {
  const header: Cell[] = ['Code', 'Project', ...d.columns.flatMap(c => SHEET_COLUMNS[c] ?? [])];
  const body = d.rows.map(r => {
    const p = r.project;
    const cells: Cell[] = [p.code, p.name];
    for (const c of d.columns) {
      switch (c) {
        case 'department':    cells.push(p.departmentName ?? ''); break;
        case 'type':          cells.push(p.typeLabel); break;
        case 'status':        cells.push(p.statusLabel); break;
        case 'rag':           cells.push(p.rag || 'Not started'); break;
        case 'pm':            cells.push(r.projectManagerName); break;
        case 'doneVsPlan':    cells.push(p.actionsDone, p.plannedPercent ?? ''); break;
        case 'completion':    cells.push(r.timeCompletion); break;
        case 'nextMilestone': cells.push(r.nextMilestone?.name ?? '', toDay(r.nextMilestone?.plannedDueDate) ?? ''); break;
        case 'due':           cells.push(toDay(p.plannedEndDate) ?? ''); break;
        case 'variance':      cells.push(p.varianceWorkingDays ?? ''); break;
        case 'openActions':   cells.push(r.actionsOpen, r.actionsOverdue); break;
        case 'lastUpdate':    cells.push(toDay(r.lastStatusUpdateAt) ?? 'Never', r.isStale ? 'Yes' : 'No'); break;
      }
    }
    return cells;
  });
  const office = d.officeTitle ? ` ${d.officeTitle}` : '';
  return { rows: [header, ...body], fileName: `${fileSafe(`Projects${office} ${toDay(d.asOf) ?? ''}`)}.xlsx` };
}

// ── portfolio.baseline-vs-forecast: the chart ────────────────────────────────

/**
 * The Gantt scale of exactly the server's months (`rangeFrom` … `rangeTo`, both inclusive) at the quarter zoom:
 * quarters over months in the header. Positions come from the Gantt helper's own functions on it.
 */
export function monthScale(from: string, to: string): GanttScale {
  const startDay = toDayNumber(from);
  const endDay = Math.max(startDay, toDayNumber(to));
  const days = endDay - startDay + 1;
  const pxPerDay = ZOOM_PX_PER_DAY.quarter;
  return { zoom: 'quarter', startDay, endDay, days, pxPerDay, width: days * pxPerDay };
}

/** A bar cut to the chart (0–100 %); null when no day of it is inside. */
export function clipped(g: BarGeometry | null): BarGeometry | null {
  if (!g) return null;
  const left = Math.max(0, g.left);
  const right = Math.min(100, g.left + g.width);
  return right > left ? { left, width: right - left } : null;
}

export interface ForecastBars {
  baseline: BarGeometry | null;
  forecast: BarGeometry | null;
  /** The forecast's days after the baseline end (marked). */
  past: BarGeometry | null;
  /** A bar runs on before or after the months drawn. */
  forecastCutStart: boolean;
  forecastCutEnd: boolean;
}

/** The three bars of one project on the scale, through the Gantt's `barGeometry`. */
export function forecastBars(scale: GanttScale, r: BaselineForecastRow): ForecastBars {
  const forecastRaw = barGeometry(scale, r.plannedStartDate, r.plannedEndDate);
  const baselineEnd = toDay(r.baselineEndDate);
  const pastFrom = r.pastBaseline && baselineEnd ? addDays(baselineEnd, 1) : null;
  return {
    baseline: r.hasBaseline ? clipped(barGeometry(scale, r.baselineStartDate, r.baselineEndDate)) : null,
    forecast: clipped(forecastRaw),
    past: pastFrom ? clipped(barGeometry(scale, pastFrom, r.plannedEndDate)) : null,
    forecastCutStart: !!forecastRaw && forecastRaw.left < 0,
    forecastCutEnd: !!forecastRaw && forecastRaw.left + forecastRaw.width > 100,
  };
}

/** "Q3 2027" → head "Q3", tail "2027" (a label without a space: all head). */
export function splitTickLabel(label: string): { head: string; tail: string } {
  const at = label.lastIndexOf(' ');
  return at < 0 ? { head: label, tail: '' } : { head: label.slice(0, at), tail: label.slice(at + 1) };
}

/** The chart's header (quarters over months) and today line, from the Gantt helper. */
export function chartFrame(scale: GanttScale, asOf: string | null | undefined) {
  return { ticks: headerTicks(scale), today: todayPosition(scale, toDay(asOf)) };
}

// ── office.actions-list ──────────────────────────────────────────────────────

/** "View all N" without a tracker target: the office's open actions under the page's context. */
export function officeOpenActionsDrill(d: PortfolioWidgetFrame, total: number): ActionDrill {
  return officeActionsDrill(d, 'Open office actions', `${total} created by the office, open`, { openOnly: true });
}
