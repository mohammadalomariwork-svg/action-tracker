/**
 * Geometry and working-day arithmetic of the project Gantt (WO-2026-11 P-3).
 *
 * Pure functions on ISO calendar days (`yyyy-MM-dd`, whole UTC days like
 * `work-calendar.util.ts`, so the browser's time zone never shifts a date):
 *  - the scale: the visible days for a zoom level, aligned to whole weeks / months /
 *    quarters, and the width in pixels (`pxPerDay` × days); positions are percentages
 *    of the scale, so the chart also prints fitted to the page;
 *  - bars: a planned span covers its start and end day (inclusive); no start = a one-day
 *    bar on the end day;
 *  - header bands, non-working-day bands, the today line;
 *  - snapping and clamping for drops and drags: dates land on working days of the
 *    project's calendar and stay inside the parent (and, for a milestone or the project,
 *    keep the children that would not move inside). A move shifts both ends by the same
 *    number of working days — the server's rule for moving a milestone with its items.
 * The server stays the authority; these only decide what the screen offers.
 */
import { addDays, fromDayNumber, isIsoDate, toDayNumber } from '../../../../shared/utils/work-calendar.util';

export type GanttZoom = 'week' | 'month' | 'quarter';

export const GANTT_ZOOMS: readonly GanttZoom[] = ['week', 'month', 'quarter'];

/** Pixels per day at each zoom level. */
export const ZOOM_PX_PER_DAY: Readonly<Record<GanttZoom, number>> = { week: 36, month: 14, quarter: 5 };

/** Days added before the earliest and after the latest date, before aligning to the zoom's unit. */
export const SCALE_PADDING_DAYS = 3;

/** Default lengths of a dropped record, in working days (both ends counted). */
export const NEW_MILESTONE_WORKING_DAYS = 10;
export const NEW_ITEM_WORKING_DAYS = 5;

/** An inclusive span of calendar days. */
export interface DaySpan {
  start: string;
  end: string;
}

/** A record's planned span; an item may have no start. */
export interface PlannedSpan {
  start: string | null;
  end: string;
}

export interface GanttScale {
  zoom: GanttZoom;
  /** First and last visible day (inclusive), as day numbers. */
  startDay: number;
  endDay: number;
  days: number;
  pxPerDay: number;
  /** Width of the track in pixels at this zoom. */
  width: number;
}

export interface BarGeometry {
  /** Percent of the track. */
  left: number;
  width: number;
}

export interface HeaderTick {
  label: string;
  /** Full text for screen readers / titles. */
  title: string;
  left: number;
  width: number;
}

export interface NonWorkingBand {
  left: number;
  width: number;
  /** "Saturday 15 Jun 2030 – Sunday 16 Jun 2030" or the holiday's name. */
  title: string;
  holiday: boolean;
}

/** The working-day questions the Gantt asks; a subset of `CalendarRules`. */
export interface WorkingDays {
  isWorkingDay(date: string): boolean;
  nextWorkingDay(date: string): string | null;
  previousWorkingDay(date: string): string | null;
  addWorkingDays(date: string, workingDays: number): string | null;
  workingDaysBetween(start: string, end: string): number;
}

/** Used while the calendar is loading or could not be loaded: every day counts (the server still decides). */
export const EVERY_DAY_WORKS: WorkingDays = {
  isWorkingDay: () => true,
  nextWorkingDay: d => d,
  previousWorkingDay: d => d,
  addWorkingDays: (d, n) => addDays(d, n),
  workingDaysBetween: (s, e) => Math.max(0, toDayNumber(e) - toDayNumber(s) + 1),
};

// ── Days ────────────────────────────────────────────────────────────────────

/** The calendar day of a wire date (`2030-06-03T00:00:00` → `2030-06-03`); null when there is none. */
export function toDay(value: string | null | undefined): string | null {
  if (!value) return null;
  const day = value.slice(0, 10);
  return isIsoDate(day) ? day : null;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

function parts(day: string): { y: number; m: number; d: number; dow: number } {
  const date = new Date(day + 'T00:00:00Z');
  return { y: date.getUTCFullYear(), m: date.getUTCMonth(), d: date.getUTCDate(), dow: date.getUTCDay() };
}

/** "Mon 3 Jun 2030". */
export function dayLabel(day: string): string {
  const p = parts(day);
  return `${WEEKDAYS[p.dow].slice(0, 3)} ${p.d} ${MONTHS[p.m]} ${p.y}`;
}

/** "3 Jun 2030". */
export function shortDayLabel(day: string): string {
  const p = parts(day);
  return `${p.d} ${MONTHS[p.m]} ${p.y}`;
}

function iso(y: number, m: number, d: number): string {
  return new Date(Date.UTC(y, m, d)).toISOString().slice(0, 10);
}

/** First day of the zoom's unit containing `day` (Monday / 1st of the month / of the quarter). */
export function unitStart(zoom: GanttZoom, day: string): string {
  const p = parts(day);
  if (zoom === 'week') return addDays(day, -((p.dow + 6) % 7));
  if (zoom === 'month') return iso(p.y, p.m, 1);
  return iso(p.y, p.m - (p.m % 3), 1);
}

/** Last day of the zoom's unit containing `day`. */
export function unitEnd(zoom: GanttZoom, day: string): string {
  const p = parts(day);
  if (zoom === 'week') return addDays(unitStart('week', day), 6);
  if (zoom === 'month') return iso(p.y, p.m + 1, 0);
  return iso(p.y, p.m - (p.m % 3) + 3, 0);
}

// ── Scale and bars ──────────────────────────────────────────────────────────

/**
 * The visible days: the project's planned dates widened to every span (and to today when
 * given), padded by {@link SCALE_PADDING_DAYS} and aligned to whole units of the zoom.
 */
export function ganttScale(zoom: GanttZoom, project: DaySpan, spans: Iterable<{ start: string | null; end: string | null }>, today?: string | null): GanttScale {
  let first = toDayNumber(project.start);
  let last = toDayNumber(project.end);
  const widen = (day: string | null | undefined) => {
    if (!day || !isIsoDate(day)) return;
    const n = toDayNumber(day);
    if (n < first) first = n;
    if (n > last) last = n;
  };
  for (const s of spans) { widen(s.start); widen(s.end); }
  widen(today);
  const start = unitStart(zoom, fromDayNumber(first - SCALE_PADDING_DAYS));
  const end = unitEnd(zoom, fromDayNumber(last + SCALE_PADDING_DAYS));
  const startDay = toDayNumber(start);
  const endDay = toDayNumber(end);
  const days = endDay - startDay + 1;
  const pxPerDay = ZOOM_PX_PER_DAY[zoom];
  return { zoom, startDay, endDay, days, pxPerDay, width: days * pxPerDay };
}

/** Percent of the track where `day` begins. */
export function dayPosition(scale: GanttScale, day: string): number {
  return (toDayNumber(day) - scale.startDay) / scale.days * 100;
}

/** A bar covering its start and end day; no start = one day on the end day; null without an end. */
export function barGeometry(scale: GanttScale, start: string | null | undefined, end: string | null | undefined): BarGeometry | null {
  const e = toDay(end);
  if (!e) return null;
  let s = toDay(start) ?? e;
  if (s > e) s = e;
  const from = toDayNumber(s) - scale.startDay;
  const to = toDayNumber(e) - scale.startDay + 1;
  return { left: from / scale.days * 100, width: Math.max(1, to - from) / scale.days * 100 };
}

/** The bar's inline style. */
export function barStyle(geometry: BarGeometry | null): Record<string, string> {
  if (!geometry) return { display: 'none' };
  return { left: `${geometry.left.toFixed(4)}%`, width: `${geometry.width.toFixed(4)}%` };
}

/** The day under a point at `fraction` (0–1) of the track, kept inside the scale. */
export function dayAtFraction(scale: GanttScale, fraction: number): string {
  const f = Math.min(1, Math.max(0, fraction));
  return fromDayNumber(scale.startDay + Math.min(scale.days - 1, Math.floor(f * scale.days)));
}

/** Calendar days a horizontal drag of `px` covers on a track `trackPx` wide (rounded to the nearest day). */
export function dragDays(scale: GanttScale, px: number, trackPx: number): number {
  if (trackPx <= 0) return 0;
  return Math.round(px / trackPx * scale.days);
}

/** The today line: the middle of today's column, or null outside the scale. */
export function todayPosition(scale: GanttScale, today: string | null | undefined): number | null {
  if (!today || !isIsoDate(today)) return null;
  const n = toDayNumber(today);
  if (n < scale.startDay || n > scale.endDay) return null;
  return (n - scale.startDay + 0.5) / scale.days * 100;
}

/**
 * The two header rows. Week zoom: months over days; month zoom: months over weeks
 * (starting Monday); quarter zoom: quarters over months. Bands are clipped to the scale.
 */
export function headerTicks(scale: GanttScale): { top: HeaderTick[]; bottom: HeaderTick[] } {
  const first = fromDayNumber(scale.startDay);
  const last = fromDayNumber(scale.endDay);
  const bands = (unit: GanttZoom, label: (day: string) => [string, string]): HeaderTick[] => {
    const out: HeaderTick[] = [];
    let cur = unitStart(unit, first);
    while (cur <= last) {
      const end = unitEnd(unit, cur);
      const from = Math.max(toDayNumber(cur), scale.startDay);
      const to = Math.min(toDayNumber(end), scale.endDay);
      const [text, title] = label(cur);
      out.push({ label: text, title, left: (from - scale.startDay) / scale.days * 100, width: (to - from + 1) / scale.days * 100 });
      cur = addDays(end, 1);
    }
    return out;
  };
  const month = (d: string): [string, string] => { const p = parts(d); return [`${MONTHS[p.m]} ${p.y}`, `${MONTHS[p.m]} ${p.y}`]; };
  if (scale.zoom === 'week') {
    const days: HeaderTick[] = [];
    for (let n = scale.startDay; n <= scale.endDay; n++) {
      const d = fromDayNumber(n);
      const p = parts(d);
      days.push({ label: `${WEEKDAYS[p.dow][0]} ${p.d}`, title: dayLabel(d), left: (n - scale.startDay) / scale.days * 100, width: 100 / scale.days });
    }
    return { top: bands('month', month), bottom: days };
  }
  if (scale.zoom === 'month') {
    return {
      top: bands('month', month),
      bottom: bands('week', d => { const p = parts(d); return [`${p.d}`, `Week of ${shortDayLabel(d)}`]; }),
    };
  }
  return {
    top: bands('quarter', d => { const p = parts(d); const q = Math.floor(p.m / 3) + 1; return [`Q${q} ${p.y}`, `Quarter ${q} ${p.y}`]; }),
    bottom: bands('month', d => { const p = parts(d); return [MONTHS[p.m], `${MONTHS[p.m]} ${p.y}`]; }),
  };
}

/**
 * Bands of non-working days (weekends, holidays) the calendar knows, as one band per run of
 * days; days the calendar does not cover are not shaded. `holidayName` names an exception.
 */
export function nonWorkingBands(
  scale: GanttScale, rules: WorkingDays | null, covers: (day: string) => boolean,
  holidayName: (day: string) => string | null = () => null,
): NonWorkingBand[] {
  if (!rules) return [];
  const bands: NonWorkingBand[] = [];
  let runStart: number | null = null;
  let runHoliday = false;
  let runNames: string[] = [];
  const close = (endExclusive: number) => {
    if (runStart === null) return;
    const from = fromDayNumber(runStart);
    const to = fromDayNumber(endExclusive - 1);
    const range = from === to ? dayLabel(from) : `${dayLabel(from)} – ${dayLabel(to)}`;
    bands.push({
      left: (runStart - scale.startDay) / scale.days * 100,
      width: (endExclusive - runStart) / scale.days * 100,
      title: runNames.length ? `${[...new Set(runNames)].join(', ')}: ${range}` : `Non-working: ${range}`,
      holiday: runHoliday,
    });
    runStart = null; runHoliday = false; runNames = [];
  };
  for (let n = scale.startDay; n <= scale.endDay; n++) {
    const day = fromDayNumber(n);
    const off = covers(day) && !rules.isWorkingDay(day);
    if (!off) { close(n); continue; }
    if (runStart === null) runStart = n;
    const name = holidayName(day);
    if (name) { runHoliday = true; runNames.push(name); }
  }
  close(scale.endDay + 1);
  return bands;
}

// ── Working days: drops ─────────────────────────────────────────────────────

/** First working day on or after the span's start that lies in it; null when it has none. */
export function firstWorkingDayIn(rules: WorkingDays, span: DaySpan): string | null {
  const d = rules.nextWorkingDay(span.start);
  return d && d <= span.end ? d : null;
}

/** Last working day on or before the span's end that lies in it; null when it has none. */
export function lastWorkingDayIn(rules: WorkingDays, span: DaySpan): string | null {
  const d = rules.previousWorkingDay(span.end);
  return d && d >= span.start ? d : null;
}

/**
 * A new record dropped on `day`, `length` working days long (both ends counted), inside
 * `parent`: it starts on the first working day from the drop day (the last one before the
 * parent's end when the drop is past it), not before the parent's first working day; when
 * the full length does not fit before the parent's last working day it is pulled earlier;
 * a parent with fewer working days than `length` is filled. Null when the parent has no working day.
 */
export function placeNew(rules: WorkingDays, day: string, length: number, parent: DaySpan): DaySpan | null {
  const first = firstWorkingDayIn(rules, parent);
  const last = lastWorkingDayIn(rules, parent);
  if (!first || !last) return null;
  let start = day > last ? last : day < first ? first : rules.nextWorkingDay(day) ?? first;
  if (start > last) start = last;
  let end = rules.addWorkingDays(start, Math.max(0, length - 1)) ?? start;
  if (end > last) {
    end = last;
    start = rules.addWorkingDays(end, -Math.max(0, length - 1)) ?? first;
    if (start < first) start = first;
  }
  return { start, end };
}

// ── Working days: moving and resizing ───────────────────────────────────────

/**
 * The number of working days that takes `from` to `to` (negative backwards, 0 for the same
 * day); null when `to` is not a working day — the server's `SignedWorkingDays`.
 */
export function signedWorkingDays(rules: WorkingDays, from: string, to: string): number | null {
  if (from === to) return 0;
  if (!rules.isWorkingDay(to)) return null;
  return to > from
    ? rules.workingDaysBetween(addDays(from, 1), to)
    : -rules.workingDaysBetween(to, addDays(from, -1));
}

/** Both ends moved by `n` working days (a missing start stays missing). */
export function moveSpan(rules: WorkingDays, span: PlannedSpan, n: number): PlannedSpan {
  if (n === 0) return { ...span };
  return {
    start: span.start ? rules.addWorkingDays(span.start, n) ?? span.start : null,
    end: rules.addWorkingDays(span.end, n) ?? span.end,
  };
}

/**
 * The same number of working days at both ends — a move the server accepts with its items
 * (`moveActionItems`); null when the change is not such a move (or is no change).
 */
export function pureShift(rules: WorkingDays, from: DaySpan, to: DaySpan): number | null {
  const a = signedWorkingDays(rules, from.start, to.start);
  const b = signedWorkingDays(rules, from.end, to.end);
  if (a === null || b === null || a !== b || a === 0) return null;
  return rules.addWorkingDays(from.start, a) === to.start && rules.addWorkingDays(from.end, a) === to.end ? a : null;
}

/** Where a dragged record may go: inside `parent`; and, when given, its start not after `pinStart`, its end not before `pinEnd` (children that stay). */
export interface DragBounds {
  parent: DaySpan;
  pinStart?: string | null;
  pinEnd?: string | null;
}

function fits(span: PlannedSpan, b: DragBounds): boolean {
  const start = span.start ?? span.end;
  return start >= b.parent.start && span.end <= b.parent.end
    && (!b.pinStart || start <= b.pinStart)
    && (!b.pinEnd || span.end >= b.pinEnd);
}

/** Working days from the span's anchor (start, or end without one) to the day `deltaDays` calendar days away. */
function workingDaysFor(rules: WorkingDays, anchor: string, deltaDays: number): number {
  if (deltaDays === 0) return 0;
  const target = addDays(anchor, deltaDays);
  return deltaDays > 0
    ? rules.workingDaysBetween(addDays(anchor, 1), target)
    : -rules.workingDaysBetween(target, addDays(anchor, -1));
}

/**
 * Dragging the whole bar `deltaDays` calendar days: both ends move by the same number of
 * working days (the days the pointer passed), as far as the bounds allow. Returns the new
 * span and that number (0 = where it was).
 */
export function dragMove(rules: WorkingDays, origin: PlannedSpan, deltaDays: number, bounds: DragBounds): { span: PlannedSpan; workingDays: number } {
  let n = workingDaysFor(rules, origin.start ?? origin.end, deltaDays);
  let span = moveSpan(rules, origin, n);
  while (n !== 0 && !fits(span, bounds)) {
    n += n > 0 ? -1 : 1;
    span = moveSpan(rules, origin, n);
  }
  return { span, workingDays: n };
}

/**
 * Dragging the start handle: the new start is the first working day from the pointer's
 * day, not before the parent's first working day, not after the end (nor `pinStart`).
 */
export function dragResizeStart(rules: WorkingDays, origin: PlannedSpan, deltaDays: number, bounds: DragBounds): PlannedSpan {
  const anchor = origin.start ?? origin.end;
  const first = firstWorkingDayIn(rules, bounds.parent) ?? bounds.parent.start;
  let start = rules.nextWorkingDay(addDays(anchor, deltaDays)) ?? anchor;
  if (start < first) start = first;
  let latest = origin.end;
  if (bounds.pinStart && bounds.pinStart < latest) latest = bounds.pinStart;
  if (start > latest) start = rules.previousWorkingDay(latest) ?? latest;
  if (start < first) start = first;
  return { start, end: origin.end };
}

/**
 * Dragging the end handle: the new end is the last working day up to the pointer's day,
 * not after the parent's last working day, not before the start (nor `pinEnd`).
 */
export function dragResizeEnd(rules: WorkingDays, origin: PlannedSpan, deltaDays: number, bounds: DragBounds): PlannedSpan {
  const last = lastWorkingDayIn(rules, bounds.parent) ?? bounds.parent.end;
  let end = rules.previousWorkingDay(addDays(origin.end, deltaDays)) ?? origin.end;
  if (end > last) end = last;
  let earliest = origin.start ?? origin.end;
  if (bounds.pinEnd && bounds.pinEnd > earliest) earliest = bounds.pinEnd;
  if (end < earliest) end = rules.nextWorkingDay(earliest) ?? earliest;
  if (end > last) end = last;
  return { start: origin.start, end };
}

/** The earliest start and latest end of the spans that lie inside `parent` (legacy spans outside it are ignored). */
export function pinsOf(spans: Iterable<PlannedSpan>, parent: DaySpan): { pinStart: string | null; pinEnd: string | null } {
  let pinStart: string | null = null;
  let pinEnd: string | null = null;
  for (const s of spans) {
    const start = s.start ?? s.end;
    if (start < parent.start || s.end > parent.end) continue;
    if (!pinStart || start < pinStart) pinStart = start;
    if (!pinEnd || s.end > pinEnd) pinEnd = s.end;
  }
  return { pinStart, pinEnd };
}

// ── WO-2026-12 F-4: planning periods and dependency arrows ──────────────────

/** A Freeze planning period on the chart, clipped to the scale. */
export interface PeriodBand {
  /** Percent of the track. */
  left: number;
  width: number;
  name: string;
  /** "Year-end freeze: Fri 20 Dec 2030 – Fri 3 Jan 2031". */
  title: string;
}

/**
 * Bands of the planning periods that lie (partly) inside the scale, each clipped to it —
 * one per period, in the order given. Days are inclusive, like a bar.
 */
export function periodBands(scale: GanttScale, periods: Iterable<{ name: string; startDate: string; endDate: string }>): PeriodBand[] {
  const out: PeriodBand[] = [];
  for (const p of periods) {
    const s = toDay(p.startDate);
    const e = toDay(p.endDate);
    if (!s || !e || e < s) continue;
    const from = Math.max(toDayNumber(s), scale.startDay);
    const to = Math.min(toDayNumber(e), scale.endDay);
    if (to < from) continue;
    const range = s === e ? dayLabel(s) : `${dayLabel(s)} – ${dayLabel(e)}`;
    out.push({
      left: (from - scale.startDay) / scale.days * 100,
      width: (to - from + 1) / scale.days * 100,
      name: p.name,
      title: `${p.name}: ${range}`,
    });
  }
  return out;
}

/** The horizontal stops of a dependency arrow, in percent of the track. */
export interface ArrowPath {
  /** The right edge of the predecessor's finishing day (where the arrow leaves). */
  fromX: number;
  /** The left edge of the successor's starting day (where the arrow points, from the left). */
  toX: number;
  /** The successor starts after the predecessor's finishing day (not a conflict): one turn half-way. */
  forward: boolean;
  /** Where it turns down (forward: half-way; back: half a day right of `fromX`). */
  turnX: number;
  /** Back only: half a day left of `toX`, where it turns again to arrive from the left. */
  backX: number;
}

/** One straight piece of an arrow: x in percent of the track, y in pixels of the chart body. */
export interface ArrowSegment { x1: number; y1: number; x2: number; y2: number }

/**
 * A dependency arrow from the end of the predecessor's finishing day to the start of the
 * successor's starting day. With room between them it turns half-way. When the successor starts
 * on or before that day (a conflict) it leaves half a day to the right, runs back between the
 * two rows and arrives from half a day to the left — the head always points right, beside the
 * successor's bar. Null when a day is missing.
 */
export function arrowPath(scale: GanttScale, predecessorEnd: string | null | undefined, successorStart: string | null | undefined): ArrowPath | null {
  const e = toDay(predecessorEnd);
  const s = toDay(successorStart);
  if (!e || !s) return null;
  const halfDay = 0.5 / scale.days * 100;
  const fromX = (toDayNumber(e) - scale.startDay + 1) / scale.days * 100;
  const toX = (toDayNumber(s) - scale.startDay) / scale.days * 100;
  // The server's conflict rule (DependencyRules): the successor starts on or before the predecessor's day.
  const forward = toX >= fromX;
  return { fromX, toX, forward, turnX: forward ? (fromX + toX) / 2 : fromX + halfDay, backX: toX - halfDay };
}

/** The pieces of an arrow between the rows at `y1` (predecessor) and `y2` (successor). */
export function arrowSegments(path: ArrowPath, y1: number, y2: number): ArrowSegment[] {
  const seg = (x1: number, ya: number, x2: number, yb: number): ArrowSegment => ({ x1, y1: ya, x2, y2: yb });
  if (path.forward) {
    return [seg(path.fromX, y1, path.turnX, y1), seg(path.turnX, y1, path.turnX, y2), seg(path.turnX, y2, path.toX, y2)];
  }
  const yMid = (y1 + y2) / 2;
  return [
    seg(path.fromX, y1, path.turnX, y1), seg(path.turnX, y1, path.turnX, yMid), seg(path.turnX, yMid, path.backX, yMid),
    seg(path.backX, yMid, path.backX, y2), seg(path.backX, y2, path.toX, y2),
  ];
}
