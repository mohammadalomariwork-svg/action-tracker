/**
 * Date-to-position geometry of the project Gantt (WO-2026-11 P-3, step 1).
 *
 * Pure functions, moved out of ProjectDetailComponent without changing a result:
 * the range is the project's planned dates widened to every milestone and action
 * item (starts only widen the start, ends only the end), padded by five days on
 * each side; positions are percentages of that range. Dates are parsed with
 * `new Date(…)` exactly as before, so a wire date without a zone is local time.
 */
import { GanttBarGeometry, GanttMonthTick, GanttRange, GanttSpan } from './gantt.model';

export const DAY_MS = 86_400_000;

/** Days added before the earliest and after the latest date. */
export const GANTT_PADDING_DAYS = 5;

/**
 * The chart's range: the project's planned start / end, widened by every span's
 * start (earlier only) and end (later only), then padded by {@link GANTT_PADDING_DAYS}.
 */
export function ganttRange(projectStart: string, projectEnd: string, spans: Iterable<GanttSpan>): GanttRange {
  let start = new Date(projectStart);
  let end = new Date(projectEnd);

  for (const span of spans) {
    if (span.start) { const d = new Date(span.start); if (d < start) start = d; }
    if (span.end)   { const d = new Date(span.end);   if (d > end)   end   = d; }
  }

  start = new Date(start.getTime() - GANTT_PADDING_DAYS * DAY_MS);
  end = new Date(end.getTime() + GANTT_PADDING_DAYS * DAY_MS);
  return { start, end, totalMs: end.getTime() - start.getTime() };
}

/**
 * Left edge and width of a bar, in percent of the range. No end = no bar (null);
 * no start = the bar starts at its end. A bar is at least one day wide and never
 * starts before the range.
 */
export function barGeometry(range: GanttRange, start: string | null | undefined, end: string | null | undefined): GanttBarGeometry | null {
  if (!end) return null;
  const s = start ? new Date(start) : new Date(end);
  const e = new Date(end);
  const leftMs = Math.max(0, s.getTime() - range.start.getTime());
  const widthMs = Math.max(DAY_MS, e.getTime() - s.getTime());
  return {
    left: leftMs / range.totalMs * 100,
    width: widthMs / range.totalMs * 100,
  };
}

/** The bar's inline style, as the template binds it (two decimals; hidden without an end). */
export function barStyle(geometry: GanttBarGeometry | null): Record<string, string> {
  if (!geometry) return { display: 'none' };
  return {
    left: `${geometry.left.toFixed(2)}%`,
    width: `${geometry.width.toFixed(2)}%`,
  };
}

/** Month bands of the header ("Jun 30"), clipped to the range; months outside it are left out. */
export function monthTicks(range: GanttRange): GanttMonthTick[] {
  const { start, end, totalMs } = range;
  const months: GanttMonthTick[] = [];
  const cur = new Date(start.getFullYear(), start.getMonth(), 1);
  while (cur <= end) {
    const mStart = new Date(cur);
    const mEnd = new Date(cur.getFullYear(), cur.getMonth() + 1, 1);
    const left = Math.max(0, (mStart.getTime() - start.getTime()) / totalMs * 100);
    const right = Math.min(100, (mEnd.getTime() - start.getTime()) / totalMs * 100);
    if (right > left) {
      months.push({
        label: mStart.toLocaleDateString('en-US', { month: 'short', year: '2-digit' }),
        left,
        width: right - left,
      });
    }
    cur.setMonth(cur.getMonth() + 1);
  }
  return months;
}

/** Position of a moment (default: now) in percent of the range, kept between 0 and 100. */
export function todayPosition(range: GanttRange, nowMs: number = Date.now()): number {
  return Math.max(0, Math.min(100, (nowMs - range.start.getTime()) / range.totalMs * 100));
}
