import { healthThresholdProblem, parseThreshold, workingDays } from './health-thresholds.util';

// The client copy of PortfolioRules.ThresholdProblem — the cases of PortfolioRulesTests and
// WorkspaceOfficeSettingsServiceTests (backend), with the server's messages.
describe('health-thresholds.util', () => {
  const BOTH = 'Set both thresholds, or neither to use the system defaults.';
  const RANGE = 'Each threshold must be between 0 and 365 working days.';
  const ORDER = 'The amber threshold must be lower than the red threshold.';

  const cases: [number | null, number | null, string | null][] = [
    [null, null, null], [1, 10, null], [0, 1, null], [364, 365, null],
    [1, null, BOTH], [null, 10, BOTH], [3, null, BOTH], [null, 3, BOTH],
    [5, 5, ORDER], [6, 5, ORDER],
    [-1, 10, RANGE], [-1, 3, RANGE], [1, 366, RANGE], [366, 365, RANGE],
  ];
  for (const [amber, red, message] of cases) {
    it(`(${amber}, ${red}) → ${message ?? 'accepted'}`, () => {
      expect(healthThresholdProblem(amber, red)).toBe(message);
    });
  }

  it('refuses a value that is not a whole number with the range message', () => {
    expect(healthThresholdProblem(1.5, 10)).toBe(RANGE);
    expect(healthThresholdProblem(Number.NaN, 10)).toBe(RANGE);
  });

  it('reads a field: empty = null, digits = the number, anything else = NaN', () => {
    expect(parseThreshold('')).toBeNull();
    expect(parseThreshold('  ')).toBeNull();
    expect(parseThreshold(' 12 ')).toBe(12);
    expect(parseThreshold('-1')).toBe(-1);
    expect(parseThreshold('1.5')).toBeNaN();
    expect(parseThreshold('ten')).toBeNaN();
  });

  it('says working days in the singular for one', () => {
    expect(workingDays(1)).toBe('1 working day');
    expect(workingDays(0)).toBe('0 working days');
    expect(workingDays(10)).toBe('10 working days');
  });
});
