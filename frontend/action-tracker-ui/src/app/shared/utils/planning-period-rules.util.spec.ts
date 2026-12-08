import {
  EMPTY_PLANNING_PERIOD_FORM, PLANNING_PERIOD_DATES_REQUIRED, PLANNING_PERIOD_END_BEFORE_START,
  PLANNING_PERIOD_NAME_REQUIRED, PLANNING_PERIOD_NAME_TOO_LONG,
  isShadedOnGantt, planningPeriodForm, planningPeriodProblems, toPlanningPeriodInput,
} from './planning-period-rules.util';
import { PlanningPeriod } from '../../models/planning-period.model';

// WO-2026-12 F-4: the client copy of PlanningPeriodRules.EnsureValid — the same messages and
// boundaries as the server (PlanningPeriodServiceTests).
describe('planning-period-rules.util (WO-2026-12 F-4)', () => {
  const ok = { ...EMPTY_PLANNING_PERIOD_FORM, name: 'Year-end freeze', startDate: '2030-12-20', endDate: '2031-01-03' };

  it('accepts a valid period, also a one-day one and one on a weekend', () => {
    expect(planningPeriodProblems(ok)).toEqual([]);
    expect(planningPeriodProblems({ ...ok, startDate: '2031-01-04', endDate: '2031-01-04' })).toEqual([]); // a Saturday
  });

  it('the name: required after trimming, 100 characters allowed, 101 refused', () => {
    expect(planningPeriodProblems({ ...ok, name: '   ' })).toEqual([PLANNING_PERIOD_NAME_REQUIRED]);
    expect(planningPeriodProblems({ ...ok, name: ' ' + 'n'.repeat(100) + ' ' })).toEqual([]);
    expect(planningPeriodProblems({ ...ok, name: 'n'.repeat(101) })).toEqual([PLANNING_PERIOD_NAME_TOO_LONG]);
  });

  it('the dates: both required, the end on or after the start', () => {
    expect(planningPeriodProblems({ ...ok, startDate: '' })).toEqual([PLANNING_PERIOD_DATES_REQUIRED]);
    expect(planningPeriodProblems({ ...ok, endDate: '' })).toEqual([PLANNING_PERIOD_DATES_REQUIRED]);
    expect(planningPeriodProblems({ ...ok, startDate: '2031-01-04', endDate: '2031-01-03' })).toEqual([PLANNING_PERIOD_END_BEFORE_START]);
  });

  it('the messages are the server\'s, word for word', () => {
    expect(PLANNING_PERIOD_NAME_REQUIRED).toBe('Name is required.');
    expect(PLANNING_PERIOD_NAME_TOO_LONG).toBe('Name must be 100 characters or fewer.');
    expect(PLANNING_PERIOD_DATES_REQUIRED).toBe('Start and end dates are required.');
    expect(PLANNING_PERIOD_END_BEFORE_START).toBe('The end date must be on or after the start date.');
  });

  it('the body sends every field (the PUT replaces them all); empty calendar = every calendar', () => {
    expect(toPlanningPeriodInput({ ...ok, name: '  Year-end freeze ' })).toEqual({
      name: 'Year-end freeze', startDate: '2030-12-20', endDate: '2031-01-03', kind: 'freeze', workCalendarId: null, isActive: true,
    });
    expect(toPlanningPeriodInput({ ...ok, kind: 'information', workCalendarId: 'K1', isActive: false }))
      .toEqual(jasmine.objectContaining({ kind: 'information', workCalendarId: 'K1', isActive: false }));
  });

  it('planningPeriodForm reads a stored period back', () => {
    const p = { id: 'x', name: 'Exams', startDate: '2031-05-16', endDate: '2031-05-27', kind: 'information', workCalendarDeleted: false,
                isActive: false, isDeleted: false, createdAt: '2026-01-01T00:00:00.000Z' } as PlanningPeriod;
    expect(planningPeriodForm(p)).toEqual({ name: 'Exams', startDate: '2031-05-16', endDate: '2031-05-27', kind: 'information', workCalendarId: '', isActive: false });
    expect(planningPeriodForm({ ...p, workCalendarId: 'K1' }).workCalendarId).toBe('K1');
  });

  it('only Freeze periods are shaded on the project Gantt', () => {
    expect(isShadedOnGantt('freeze')).toBeTrue();
    expect(isShadedOnGantt('information')).toBeFalse();
  });
});
