import { barGeometry, barStyle, DAY_MS, ganttRange, monthTicks, todayPosition } from './gantt-layout.util';
import { GanttRange, GanttSpan } from './gantt.model';

/**
 * WO-2026-11 P-3 step 1: the geometry moved out of ProjectDetailComponent must give
 * exactly what the component gave. The `legacy*` functions below are the component's
 * code before the move, copied verbatim (only `this.` removed), and every result is
 * compared with them; the named cases pin the numbers themselves.
 */
interface LegacyMs { plannedStartDate: string | null; plannedDueDate: string | null }
interface LegacyAction { startDate: string | null; dueDate: string | null }

function legacyRange(prj: { plannedStartDate: string; plannedEndDate: string }, ganttMilestones: LegacyMs[], ganttActions: LegacyAction[]) {
  let start = new Date(prj.plannedStartDate);
  let end   = new Date(prj.plannedEndDate);

  for (const ms of ganttMilestones) {
    if (ms.plannedStartDate) { const d = new Date(ms.plannedStartDate); if (d < start) start = d; }
    if (ms.plannedDueDate)   { const d = new Date(ms.plannedDueDate);   if (d > end)   end   = d; }
  }
  for (const a of ganttActions) {
    if (a.startDate) { const d = new Date(a.startDate); if (d < start) start = d; }
    if (a.dueDate)   { const d = new Date(a.dueDate);   if (d > end)   end   = d; }
  }
  start = new Date(start.getTime() - 5 * 86_400_000);
  end   = new Date(end.getTime()   + 5 * 86_400_000);
  return { start, end, totalMs: end.getTime() - start.getTime() };
}

function legacyBarStyle(range: GanttRange, startStr: string | null, endStr: string | null): Record<string, string> {
  if (!endStr) return { display: 'none' };
  const { start, totalMs } = range;
  const s = startStr ? new Date(startStr) : new Date(endStr);
  const e = new Date(endStr);
  const leftMs  = Math.max(0, s.getTime() - start.getTime());
  const widthMs = Math.max(86_400_000, e.getTime() - s.getTime());
  return {
    left:  `${(leftMs  / totalMs * 100).toFixed(2)}%`,
    width: `${(widthMs / totalMs * 100).toFixed(2)}%`,
  };
}

function legacyMonths(range: GanttRange): { label: string; left: number; width: number }[] {
  const { start, end, totalMs } = range;
  const months: { label: string; left: number; width: number }[] = [];
  const cur = new Date(start.getFullYear(), start.getMonth(), 1);
  while (cur <= end) {
    const mStart = new Date(cur);
    const mEnd   = new Date(cur.getFullYear(), cur.getMonth() + 1, 1);
    const left   = Math.max(0,   (mStart.getTime() - start.getTime()) / totalMs * 100);
    const right  = Math.min(100, (mEnd.getTime()   - start.getTime()) / totalMs * 100);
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

function legacyToday(range: GanttRange, now: number): number {
  const { start, totalMs } = range;
  return Math.max(0, Math.min(100, (now - start.getTime()) / totalMs * 100));
}

const spansOf = (ms: LegacyMs[], actions: LegacyAction[]): GanttSpan[] => [
  ...ms.map(m => ({ start: m.plannedStartDate, end: m.plannedDueDate })),
  ...actions.map(a => ({ start: a.startDate, end: a.dueDate })),
];

describe('gantt-layout.util (WO-2026-11 P-3)', () => {
  // Local wire dates (no zone), as the API sends them; the results do not depend on the zone.
  const project = { plannedStartDate: '2030-06-03T00:00:00', plannedEndDate: '2030-07-05T00:00:00' };

  describe('ganttRange', () => {
    it('pads the project dates by five days when nothing lies outside them', () => {
      const r = ganttRange(project.plannedStartDate, project.plannedEndDate, []);
      expect(r.start.getTime()).toBe(new Date('2030-05-29T00:00:00').getTime());
      expect(r.end.getTime()).toBe(new Date('2030-07-10T00:00:00').getTime());
      expect(r.totalMs).toBe(r.end.getTime() - r.start.getTime());
    });

    it('widens to a milestone or item that starts earlier or ends later', () => {
      const r = ganttRange(project.plannedStartDate, project.plannedEndDate, [
        { start: '2030-05-20T00:00:00', end: '2030-06-10T00:00:00' },
        { start: '2030-06-10T00:00:00', end: '2030-07-20T00:00:00' },
      ]);
      expect(r.start.getTime()).toBe(new Date('2030-05-15T00:00:00').getTime());
      expect(r.end.getTime()).toBe(new Date('2030-07-25T00:00:00').getTime());
    });

    it('uses a start only to widen the start and an end only to widen the end (as before)', () => {
      // A record that starts after the project's end does not push the end out.
      const r = ganttRange(project.plannedStartDate, project.plannedEndDate, [
        { start: '2030-08-01T00:00:00', end: null },
        { start: null, end: '2030-05-01T00:00:00' },
      ]);
      expect(r.start.getTime()).toBe(new Date('2030-05-29T00:00:00').getTime());
      expect(r.end.getTime()).toBe(new Date('2030-07-10T00:00:00').getTime());
    });
  });

  describe('barGeometry / barStyle', () => {
    const range = ganttRange(project.plannedStartDate, project.plannedEndDate, []);   // 42 days

    it('places a bar as percentages of the range', () => {
      const g = barGeometry(range, '2030-06-03T00:00:00', '2030-06-24T00:00:00')!;
      expect(g.left).toBeCloseTo(5 / 42 * 100, 10);
      expect(g.width).toBeCloseTo(21 / 42 * 100, 10);
      expect(barStyle(g)).toEqual({ left: '11.90%', width: '50.00%' });
    });

    it('hides a bar without an end', () => {
      expect(barGeometry(range, '2030-06-03T00:00:00', null)).toBeNull();
      expect(barStyle(null)).toEqual({ display: 'none' });
    });

    it('starts a bar without a start at its end, one day wide', () => {
      const g = barGeometry(range, null, '2030-06-24T00:00:00')!;
      expect(g.left).toBeCloseTo(26 / 42 * 100, 10);
      expect(g.width).toBeCloseTo(1 / 42 * 100, 10);
    });

    it('is at least one day wide and never starts before the range', () => {
      const sameDay = barGeometry(range, '2030-06-10T00:00:00', '2030-06-10T00:00:00')!;
      expect(sameDay.width).toBeCloseTo(DAY_MS / range.totalMs * 100, 10);
      const early = barGeometry(range, '2030-01-01T00:00:00', '2030-06-10T00:00:00')!;
      expect(early.left).toBe(0);
    });
  });

  describe('monthTicks', () => {
    it('lists each month the range touches, clipped to it, with a short label', () => {
      const range = ganttRange(project.plannedStartDate, project.plannedEndDate, []);   // 29 May – 10 Jul 2030
      const ticks = monthTicks(range);
      expect(ticks.map(t => t.label)).toEqual(['May 30', 'Jun 30', 'Jul 30']);
      expect(ticks[0].left).toBe(0);
      const total = ticks.reduce((sum, t) => sum + t.width, 0);
      expect(total).toBeCloseTo(100, 10);
      expect(ticks[1].left).toBeCloseTo(3 / 42 * 100, 1);
    });
  });

  describe('todayPosition', () => {
    const range = ganttRange(project.plannedStartDate, project.plannedEndDate, []);
    it('is the share of the range before the moment, kept between 0 and 100', () => {
      expect(todayPosition(range, range.start.getTime() + 21 * DAY_MS)).toBeCloseTo(50, 10);
      expect(todayPosition(range, range.start.getTime() - DAY_MS)).toBe(0);
      expect(todayPosition(range, range.end.getTime() + DAY_MS)).toBe(100);
    });
  });

  describe('same results as the code it replaces', () => {
    // Deterministic pseudo-random data sets: dates around 2026–2031, some missing.
    let seed = 20261201;
    const rnd = () => (seed = (seed * 1103515245 + 12345) % 2147483648) / 2147483648;
    const day = (base: number, spread: number) => {
      const d = new Date(2026, 0, 1 + Math.floor(base + rnd() * spread));
      const p = (n: number) => String(n).padStart(2, '0');
      return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T00:00:00`;
    };
    const maybe = (v: string) => (rnd() < 0.15 ? null : v);

    for (let set = 0; set < 40; set++) {
      it(`data set ${set + 1}`, () => {
        const base = rnd() * 1500;
        const prj = { plannedStartDate: day(base, 20), plannedEndDate: day(base + 60, 200) };
        const ms: LegacyMs[] = Array.from({ length: Math.floor(rnd() * 6) }, () =>
          ({ plannedStartDate: maybe(day(base - 30, 200)), plannedDueDate: maybe(day(base + 30, 260)) }));
        const actions: LegacyAction[] = Array.from({ length: Math.floor(rnd() * 12) }, () =>
          ({ startDate: maybe(day(base - 40, 240)), dueDate: maybe(day(base + 20, 280)) }));

        const legacy = legacyRange(prj, ms, actions);
        const range = ganttRange(prj.plannedStartDate, prj.plannedEndDate, spansOf(ms, actions));
        expect(range.start.getTime()).toBe(legacy.start.getTime());
        expect(range.end.getTime()).toBe(legacy.end.getTime());
        expect(range.totalMs).toBe(legacy.totalMs);

        for (const s of [...ms.map(m => [m.plannedStartDate, m.plannedDueDate]), ...actions.map(a => [a.startDate, a.dueDate]),
          [prj.plannedStartDate, prj.plannedEndDate]] as [string | null, string | null][]) {
          expect(barStyle(barGeometry(range, s[0], s[1]))).toEqual(legacyBarStyle(legacy, s[0], s[1]));
        }
        expect(monthTicks(range)).toEqual(legacyMonths(legacy));
        const now = range.start.getTime() + rnd() * (range.totalMs * 1.4) - range.totalMs * 0.2;
        expect(todayPosition(range, now)).toBe(legacyToday(legacy, now));
      });
    }
  });
});
