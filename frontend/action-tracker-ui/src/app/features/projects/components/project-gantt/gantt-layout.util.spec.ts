import { createCalendarRules } from '../../../../shared/utils/work-calendar.util';
import {
  EVERY_DAY_WORKS, barGeometry, barStyle, dayAtFraction, dayPosition, dragDays, dragMove, dragResizeEnd,
  dragResizeStart, firstWorkingDayIn, ganttScale, headerTicks, lastWorkingDayIn, moveSpan, nonWorkingBands,
  pinsOf, placeNew, pureShift, signedWorkingDays, toDay, todayPosition, unitEnd, unitStart, WorkingDays,
  arrowPath, arrowSegments, periodBands,
} from './gantt-layout.util';

/**
 * WO-2026-11 P-3: the Gantt's geometry, working-day snapping and clamping inside a parent.
 * Calendar: Monday–Friday with a holiday on Wednesday 12 June 2030. June 2030: Mon 3, Fri 7,
 * Mon 10, Fri 14, Mon 17, Fri 21, Mon 24, Fri 28.
 */
describe('gantt-layout.util (WO-2026-11 P-3)', () => {
  const day = (dow: string, working: boolean) =>
    ({ dayOfWeek: dow, isWorkingDay: working, startTime: working ? '08:00:00' : null, endTime: working ? '17:00:00' : null });
  const rules: WorkingDays = createCalendarRules(
    [day('sunday', false), day('monday', true), day('tuesday', true), day('wednesday', true), day('thursday', true), day('friday', true), day('saturday', false)] as any,
    [{ id: 'H', name: 'Holiday', startDate: '2030-06-12', endDate: '2030-06-12', isWorkingDay: false, startTime: null, endTime: null }] as any);

  describe('days', () => {
    it('reads the calendar day of a wire date', () => {
      expect(toDay('2030-06-03T00:00:00')).toBe('2030-06-03');
      expect(toDay('2030-06-03T00:00:00Z')).toBe('2030-06-03');
      expect(toDay(null)).toBeNull();
      expect(toDay('soon')).toBeNull();
    });

    it('aligns to whole weeks (Monday), months and quarters', () => {
      expect(unitStart('week', '2030-06-05')).toBe('2030-06-03');
      expect(unitEnd('week', '2030-06-05')).toBe('2030-06-09');
      expect(unitStart('week', '2030-06-09')).toBe('2030-06-03');   // a Sunday belongs to the week before
      expect(unitStart('month', '2030-06-17')).toBe('2030-06-01');
      expect(unitEnd('month', '2030-02-10')).toBe('2030-02-28');
      expect(unitStart('quarter', '2030-05-20')).toBe('2030-04-01');
      expect(unitEnd('quarter', '2030-05-20')).toBe('2030-06-30');
    });
  });

  describe('scale and bars', () => {
    const project = { start: '2030-06-03', end: '2030-06-28' };

    it('covers the project and every record, padded and aligned to the zoom, at its pixels per day', () => {
      const week = ganttScale('week', project, [{ start: '2030-05-29', end: '2030-07-02' }]);
      expect([week.startDay, week.endDay].map(n => new Date(n * 86_400_000).toISOString().slice(0, 10)))
        .toEqual(['2030-05-20', '2030-07-07']);
      expect(week.days).toBe(49);
      expect(week.width).toBe(49 * 36);
      const month = ganttScale('month', project, []);
      expect(month.days).toBe(92);   // May, June and July (the padding reaches 31 May and 1 July)
      const quarter = ganttScale('quarter', project, []);
      expect(quarter.days).toBe(91 + 92);   // Q2 and Q3 (padding reaches 1 Jul)
      expect(quarter.pxPerDay).toBe(5);
    });

    it('widens to today when it lies outside', () => {
      const s = ganttScale('month', project, [], '2030-08-15');
      expect(new Date(s.endDay * 86_400_000).toISOString().slice(0, 10)).toBe('2030-08-31');
    });

    it('draws a bar over its start and end day (inclusive)', () => {
      const s = ganttScale('week', project, []);   // 27 May – 7 Jul: 42 days
      expect(s.days).toBe(42);
      const g = barGeometry(s, '2030-06-03T00:00:00', '2030-06-14T00:00:00')!;
      expect(g.left).toBeCloseTo(7 / 42 * 100, 10);
      expect(g.width).toBeCloseTo(12 / 42 * 100, 10);
      expect(barStyle(g)).toEqual({ left: '16.6667%', width: '28.5714%' });
      expect(dayPosition(s, '2030-06-03')).toBeCloseTo(g.left, 10);
    });

    it('draws one day on the end without a start, nothing without an end, one day when the end is before the start', () => {
      const s = ganttScale('week', project, []);
      expect(barGeometry(s, null, '2030-06-14')!.width).toBeCloseTo(100 / 42, 10);
      expect(barGeometry(s, '2030-06-03', null)).toBeNull();
      expect(barStyle(null)).toEqual({ display: 'none' });
      expect(barGeometry(s, '2030-06-20', '2030-06-14')!.width).toBeCloseTo(100 / 42, 10);
    });

    it('turns a point and a drag into days, and puts today in the middle of its column', () => {
      const s = ganttScale('week', project, []);
      expect(dayAtFraction(s, 0)).toBe('2030-05-27');
      expect(dayAtFraction(s, 7.5 / 42)).toBe('2030-06-03');
      expect(dayAtFraction(s, 1)).toBe('2030-07-07');
      expect(dayAtFraction(s, -3)).toBe('2030-05-27');
      expect(dragDays(s, 36 * 3 + 10, s.width)).toBe(3);
      expect(dragDays(s, -36 * 2 + 20, s.width)).toBe(-1);
      expect(todayPosition(s, '2030-06-03')).toBeCloseTo(7.5 / 42 * 100, 10);
      expect(todayPosition(s, '2031-01-01')).toBeNull();
    });
  });

  describe('header and shading', () => {
    it('labels months over days (week), months over weeks (month), quarters over months (quarter)', () => {
      const week = headerTicks(ganttScale('week', { start: '2030-06-03', end: '2030-06-14' }, []));
      expect(week.top.map(t => t.label)).toEqual(['May 2030', 'Jun 2030']);
      expect(week.bottom[0]).toEqual(jasmine.objectContaining({ label: 'M 27', title: 'Mon 27 May 2030' }));
      const total = (ticks: { width: number }[]) => ticks.reduce((n, t) => n + t.width, 0);
      expect(total(week.bottom)).toBeCloseTo(100, 8);
      expect(total(week.top)).toBeCloseTo(100, 8);

      const month = headerTicks(ganttScale('month', { start: '2030-06-03', end: '2030-06-14' }, []));
      expect(month.top.map(t => t.label)).toEqual(['May 2030', 'Jun 2030']);
      expect(month.bottom[0].title).toBe('Week of 29 Apr 2030');   // clipped to 1 May
      expect(month.bottom[0].left).toBe(0);
      expect(total(month.bottom)).toBeCloseTo(100, 8);

      const quarter = headerTicks(ganttScale('quarter', { start: '2030-06-03', end: '2030-06-14' }, []));
      expect(quarter.top.map(t => t.label)).toEqual(['Q2 2030']);
      expect(quarter.bottom.map(t => t.label)).toEqual(['Apr', 'May', 'Jun']);
    });

    it('shades runs of non-working days the calendar knows, names holidays, skips what it does not cover', () => {
      const s = ganttScale('week', { start: '2030-06-03', end: '2030-06-14' }, []);   // 27 May – 23 Jun (28 days)
      const bands = nonWorkingBands(s, rules, d => d >= '2030-06-01', d => (d === '2030-06-12' ? 'Holiday' : null));
      expect(bands.map(b => b.title)).toEqual([
        'Non-working: Sat 1 Jun 2030 – Sun 2 Jun 2030',
        'Non-working: Sat 8 Jun 2030 – Sun 9 Jun 2030',
        'Holiday: Wed 12 Jun 2030',
        'Non-working: Sat 15 Jun 2030 – Sun 16 Jun 2030',
        'Non-working: Sat 22 Jun 2030 – Sun 23 Jun 2030',
      ]);
      expect(bands[2].holiday).toBeTrue();
      expect(bands[0].left).toBeCloseTo(5 / 28 * 100, 10);
      expect(bands[0].width).toBeCloseTo(2 / 28 * 100, 10);
      expect(nonWorkingBands(s, null, () => true)).toEqual([]);
    });
  });

  describe('snapping a drop inside the parent', () => {
    const june = { start: '2030-06-03', end: '2030-06-28' };

    it('finds the first and last working day of a span', () => {
      expect(firstWorkingDayIn(rules, { start: '2030-06-08', end: '2030-06-20' })).toBe('2030-06-10');
      expect(lastWorkingDayIn(rules, { start: '2030-06-03', end: '2030-06-16' })).toBe('2030-06-14');
      expect(firstWorkingDayIn(rules, { start: '2030-06-15', end: '2030-06-16' })).toBeNull();
    });

    it('starts on the next working day and counts the length in working days, skipping weekends and holidays', () => {
      // Dropped on Saturday 8 June: starts Monday 10; 5 working days skip the holiday on the 12th.
      expect(placeNew(rules, '2030-06-08', 5, june)).toEqual({ start: '2030-06-10', end: '2030-06-17' });
      // A 10-working-day milestone from Monday 3 June ends Monday 17 (the holiday counts as off).
      expect(placeNew(rules, '2030-06-03', 10, june)).toEqual({ start: '2030-06-03', end: '2030-06-17' });
    });

    it('is clamped into the parent: pulled earlier when the length does not fit, filling a short parent', () => {
      expect(placeNew(rules, '2030-06-26', 5, june)).toEqual({ start: '2030-06-24', end: '2030-06-28' });
      expect(placeNew(rules, '2030-07-15', 5, june)).toEqual({ start: '2030-06-24', end: '2030-06-28' });
      expect(placeNew(rules, '2030-05-01', 5, june)).toEqual({ start: '2030-06-03', end: '2030-06-07' });
      expect(placeNew(rules, '2030-06-05', 10, { start: '2030-06-03', end: '2030-06-07' })).toEqual({ start: '2030-06-03', end: '2030-06-07' });
      expect(placeNew(rules, '2030-06-15', 5, { start: '2030-06-15', end: '2030-06-16' })).toBeNull();
    });

    it('treats every day as working without a calendar', () => {
      expect(placeNew(EVERY_DAY_WORKS, '2030-06-08', 5, june)).toEqual({ start: '2030-06-08', end: '2030-06-12' });
    });
  });

  describe('moving and resizing', () => {
    const june = { start: '2030-06-03', end: '2030-06-28' };
    const item = { start: '2030-06-10', end: '2030-06-14' };

    it('counts working days between two days like the server', () => {
      expect(signedWorkingDays(rules, '2030-06-10', '2030-06-17')).toBe(4);   // 11, 13, 14, 17 (12 is a holiday)
      expect(signedWorkingDays(rules, '2030-06-10', '2030-06-07')).toBe(-1);
      expect(signedWorkingDays(rules, '2030-06-10', '2030-06-10')).toBe(0);
      expect(signedWorkingDays(rules, '2030-06-10', '2030-06-15')).toBeNull();
    });

    it('moves both ends by the same working days, keeping a missing start missing', () => {
      expect(moveSpan(rules, item, 2)).toEqual({ start: '2030-06-13', end: '2030-06-18' });
      expect(moveSpan(rules, { start: null, end: '2030-06-14' }, -2)).toEqual({ start: null, end: '2030-06-11' });
    });

    it('recognises a pure shift (the move the server accepts with the items) and nothing else', () => {
      expect(pureShift(rules, { start: '2030-06-10', end: '2030-06-21' }, { start: '2030-06-13', end: '2030-06-25' })).toBe(2);
      expect(pureShift(rules, { start: '2030-06-10', end: '2030-06-21' }, { start: '2030-06-13', end: '2030-06-24' })).toBeNull();
      expect(pureShift(rules, { start: '2030-06-10', end: '2030-06-21' }, { start: '2030-06-10', end: '2030-06-21' })).toBeNull();
    });

    it('drags a bar by the working days the pointer passed, snapped to working days', () => {
      // 5 calendar days right of Monday 10: Saturday 15 → 3 working days (11, 13, 14).
      expect(dragMove(rules, item, 5, { parent: june })).toEqual({ span: { start: '2030-06-14', end: '2030-06-19' }, workingDays: 3 });
      // 3 calendar days left of Monday 10 is Friday 7: one working day.
      expect(dragMove(rules, item, -3, { parent: june })).toEqual({ span: { start: '2030-06-07', end: '2030-06-13' }, workingDays: -1 });
      expect(dragMove(rules, item, 0, { parent: june }).workingDays).toBe(0);
    });

    it('cannot drag a bar outside its parent', () => {
      const r = dragMove(rules, item, 60, { parent: june });
      expect(r.span.end <= '2030-06-28').toBeTrue();
      // The item spans the holiday (4 working days); moved 10 working days it keeps 4.
      expect(r.span).toEqual({ start: '2030-06-25', end: '2030-06-28' });
      expect(dragMove(rules, item, -60, { parent: june }).span).toEqual({ start: '2030-06-03', end: '2030-06-06' });
    });

    it('keeps children that would not move inside a moved milestone', () => {
      const milestone = { start: '2030-06-10', end: '2030-06-21' };
      const pins = pinsOf([{ start: '2030-06-13', end: '2030-06-18' }, { start: '2030-05-01', end: '2030-05-02' }], milestone);
      expect(pins).toEqual({ pinStart: '2030-06-13', pinEnd: '2030-06-18' });   // the one outside is ignored
      const r = dragMove(rules, milestone, 30, { parent: june, ...pins });
      expect(r.span.start! <= '2030-06-13').toBeTrue();
      expect(r.span).toEqual({ start: '2030-06-13', end: '2030-06-25' });
    });

    it('resizes the start on working days, inside the parent and not past the end or a child', () => {
      expect(dragResizeStart(rules, item, -2, { parent: june })).toEqual({ start: '2030-06-10', end: '2030-06-14' });   // Saturday → Monday
      expect(dragResizeStart(rules, item, -3, { parent: june })).toEqual({ start: '2030-06-07', end: '2030-06-14' });
      expect(dragResizeStart(rules, item, -30, { parent: june })).toEqual({ start: '2030-06-03', end: '2030-06-14' });
      expect(dragResizeStart(rules, item, 30, { parent: june })).toEqual({ start: '2030-06-14', end: '2030-06-14' });
      expect(dragResizeStart(rules, item, 30, { parent: june, pinStart: '2030-06-11' })).toEqual({ start: '2030-06-11', end: '2030-06-14' });
      expect(dragResizeStart(rules, { start: null, end: '2030-06-14' }, -4, { parent: june })).toEqual({ start: '2030-06-10', end: '2030-06-14' });
    });

    it('resizes the end on working days, inside the parent and not before the start or a child', () => {
      expect(dragResizeEnd(rules, item, 1, { parent: june })).toEqual({ start: '2030-06-10', end: '2030-06-14' });     // Saturday → Friday
      expect(dragResizeEnd(rules, item, 3, { parent: june })).toEqual({ start: '2030-06-10', end: '2030-06-17' });
      expect(dragResizeEnd(rules, item, 30, { parent: june })).toEqual({ start: '2030-06-10', end: '2030-06-28' });
      expect(dragResizeEnd(rules, item, -30, { parent: june })).toEqual({ start: '2030-06-10', end: '2030-06-10' });
      expect(dragResizeEnd(rules, item, -30, { parent: june, pinEnd: '2030-06-13' })).toEqual({ start: '2030-06-10', end: '2030-06-13' });
      expect(dragResizeEnd(rules, item, -2, { parent: june })).toEqual({ start: '2030-06-10', end: '2030-06-11' });   // skips the holiday
    });
  });
});

/**
 * WO-2026-12 F-4: Freeze planning periods as bands, and the arrows between two milestones.
 * Week zoom over June 2030: the scale runs Mon 27 May – Sun 7 Jul 2030 (42 days).
 */
describe('gantt-layout.util — planning periods and dependency arrows (WO-2026-12 F-4)', () => {
  const scale = ganttScale('week', { start: '2030-06-03', end: '2030-06-28' }, []);
  const pct = (days: number) => days / scale.days * 100;

  it('the scale is what the cases below assume', () => {
    expect(scale.days).toBe(42);
    expect(dayPosition(scale, '2030-05-27')).toBe(0);
  });

  describe('periodBands', () => {
    it('covers each period’s days, both ends counted, named in its title', () => {
      const [b] = periodBands(scale, [{ name: 'Mid-year freeze', startDate: '2030-06-10', endDate: '2030-06-14' }]);
      expect(b.left).toBeCloseTo(pct(14), 6);
      expect(b.width).toBeCloseTo(pct(5), 6);
      expect(b.name).toBe('Mid-year freeze');
      expect(b.title).toBe('Mid-year freeze: Mon 10 Jun 2030 – Fri 14 Jun 2030');
    });

    it('a one-day period is one day wide and names the day once', () => {
      const [b] = periodBands(scale, [{ name: 'Audit', startDate: '2030-06-12', endDate: '2030-06-12' }]);
      expect(b.width).toBeCloseTo(pct(1), 6);
      expect(b.title).toBe('Audit: Wed 12 Jun 2030');
    });

    it('is clipped to the scale and drops periods outside it (also on the day after the last)', () => {
      const bands = periodBands(scale, [
        { name: 'Starts before', startDate: '2030-05-01', endDate: '2030-05-28' },
        { name: 'Ends after', startDate: '2030-07-06', endDate: '2030-08-30' },
        { name: 'Before', startDate: '2030-04-01', endDate: '2030-05-26' },
        { name: 'After', startDate: '2030-07-08', endDate: '2030-07-20' },
      ]);
      expect(bands.map(b => b.name)).toEqual(['Starts before', 'Ends after']);
      expect(bands[0].left).toBe(0);
      expect(bands[0].width).toBeCloseTo(pct(2), 6);
      expect(bands[1].left).toBeCloseTo(pct(40), 6);
      expect(bands[1].width).toBeCloseTo(pct(2), 6);
      expect(bands[1].title).toBe('Ends after: Sat 6 Jul 2030 – Fri 30 Aug 2030');   // the whole period, not the clipped part
    });

    it('skips a period without dates or with the end before the start', () => {
      expect(periodBands(scale, [
        { name: 'No end', startDate: '2030-06-10', endDate: '' },
        { name: 'Reversed', startDate: '2030-06-14', endDate: '2030-06-10' },
      ])).toEqual([]);
    });
  });

  describe('arrowPath and arrowSegments', () => {
    it('leaves at the end of the predecessor’s day and points at the start of the successor’s, turning half-way', () => {
      const path = arrowPath(scale, '2030-06-07T00:00:00Z', '2030-06-17')!;
      expect(path.forward).toBeTrue();
      expect(path.fromX).toBeCloseTo(pct(12), 6);   // end of Fri 7 Jun
      expect(path.toX).toBeCloseTo(pct(21), 6);     // start of Mon 17 Jun
      expect(path.turnX).toBeCloseTo(pct(16.5), 6);
      const segs = arrowSegments(path, 40, 100);
      expect(segs.length).toBe(3);
      expect(segs[0]).toEqual({ x1: path.fromX, y1: 40, x2: path.turnX, y2: 40 });
      expect(segs[1]).toEqual({ x1: path.turnX, y1: 40, x2: path.turnX, y2: 100 });
      expect(segs[2]).toEqual({ x1: path.turnX, y1: 100, x2: path.toX, y2: 100 });
    });

    it('the next day is still forward (no slack, no conflict)', () => {
      const path = arrowPath(scale, '2030-06-07', '2030-06-08')!;
      expect(path.forward).toBeTrue();
      expect(path.toX).toBeCloseTo(path.fromX, 9);
      expect(path.turnX).toBeCloseTo(path.fromX, 9);
    });

    it('a successor starting on the predecessor’s finishing day loops back and still arrives from the left', () => {
      const path = arrowPath(scale, '2030-06-14', '2030-06-14')!;
      expect(path.forward).toBeFalse();
      expect(path.turnX).toBeCloseTo(path.fromX + pct(0.5), 6);
      expect(path.backX).toBeCloseTo(path.toX - pct(0.5), 6);
      const segs = arrowSegments(path, 100, 40);
      expect(segs.length).toBe(5);
      expect(segs[2].y1).toBe(70);                       // runs back half-way between the rows
      expect(segs[4]).toEqual({ x1: path.backX, y1: 40, x2: path.toX, y2: 40 });
      expect(segs[4].x2).toBeGreaterThan(segs[4].x1);    // the last piece points right, at the bar's start
    });

    it('is null when a day is missing', () => {
      expect(arrowPath(scale, null, '2030-06-10')).toBeNull();
      expect(arrowPath(scale, '2030-06-10', undefined)).toBeNull();
    });
  });
});
