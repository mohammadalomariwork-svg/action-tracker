import {
  baselineVarianceLabel,
  baselineVarianceTone,
  plannedDatesChanged,
  reasonRequiredForProjectEnd,
  REASON_REQUIRED_FOR_LATER_END,
  scheduleCauseLabel,
  scheduleReasonProblem,
  scheduleReasonValue,
  shiftLabel,
} from './schedule-baseline.util';

describe('schedule-baseline.util (WO-2026-11 P-4b)', () => {
  it('compares planned dates by calendar day', () => {
    expect(plannedDatesChanged({ start: '2030-06-03T00:00:00Z', end: '2030-06-28' }, { start: '2030-06-03', end: '2030-06-28' })).toBeFalse();
    expect(plannedDatesChanged({ start: null, end: '2030-06-28' }, { start: '2030-06-04', end: '2030-06-28' })).toBeTrue();
    expect(plannedDatesChanged({ start: '2030-06-03', end: '2030-06-28' }, { start: '2030-06-03', end: '2030-07-05' })).toBeTrue();
  });

  it('D3 (copy of the server rule): a reason is required only when a baselined project ends later', () => {
    expect(reasonRequiredForProjectEnd(true, '2030-06-28', '2030-07-05')).toBeTrue();
    expect(reasonRequiredForProjectEnd(true, '2030-06-28', '2030-06-21')).toBeFalse();
    expect(reasonRequiredForProjectEnd(true, '2030-06-28', '2030-06-28T00:00:00')).toBeFalse();
    expect(reasonRequiredForProjectEnd(false, '2030-06-28', '2030-07-05')).toBeFalse();
  });

  it('checks and trims the reason like the server', () => {
    expect(scheduleReasonProblem('  ', true)).toBe(REASON_REQUIRED_FOR_LATER_END);
    expect(scheduleReasonProblem('', false)).toBeNull();
    expect(scheduleReasonProblem('x'.repeat(1001), false)).toContain('at most 1000');
    expect(scheduleReasonValue('  Scope  ')).toBe('Scope');
    expect(scheduleReasonValue('   ')).toBeUndefined();
  });

  it('labels variance, shifts and causes', () => {
    expect(baselineVarianceLabel(5)).toBe('5 days late');
    expect(baselineVarianceLabel(-1)).toBe('1 day early');
    expect(baselineVarianceLabel(0)).toBe('On the baseline');
    expect(baselineVarianceLabel(null)).toBeNull();
    expect(baselineVarianceTone(3)).toBe('late');
    expect(baselineVarianceTone(-3)).toBe('ok');
    expect(shiftLabel(7)).toBe('+7 days');
    expect(shiftLabel(-1)).toBe('−1 day');
    expect(shiftLabel(0)).toBe('unchanged');
    expect(scheduleCauseLabel('approvedRequest')).toBe('Approved date-change request');
    expect(scheduleCauseLabel('followsMilestone')).toBe('Moved with its milestone');   // WO-2026-11 P-3 (item 7)
    expect(scheduleCauseLabel('direct')).toBeNull();
  });
});
