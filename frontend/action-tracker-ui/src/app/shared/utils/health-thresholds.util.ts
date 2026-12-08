/**
 * Project health thresholds of a workspace (WO-2026-12 F-6, AM-3) — the client copy of
 * `PortfolioRules.ThresholdProblem` (`DashboardRules.cs`): both values or neither ("use the system defaults"),
 * each a whole number of working days from 0 to 365, amber below red. **Change both together** — the spec repeats
 * the server's cases.
 */

/** `HealthThresholds.MinWorkingDays` / `MaxWorkingDays`. */
export const HEALTH_THRESHOLD_MIN = 0;
export const HEALTH_THRESHOLD_MAX = 365;

/** The server's message for a pair it refuses, or null when it accepts it. */
export function healthThresholdProblem(amberFromWorkingDays: number | null, redAboveWorkingDays: number | null): string | null {
  if (amberFromWorkingDays === null && redAboveWorkingDays === null) return null;
  if (amberFromWorkingDays === null || redAboveWorkingDays === null)
    return 'Set both thresholds, or neither to use the system defaults.';
  const outside = (v: number) => !Number.isInteger(v) || v < HEALTH_THRESHOLD_MIN || v > HEALTH_THRESHOLD_MAX;
  if (outside(amberFromWorkingDays) || outside(redAboveWorkingDays))
    return `Each threshold must be between ${HEALTH_THRESHOLD_MIN} and ${HEALTH_THRESHOLD_MAX} working days.`;
  if (amberFromWorkingDays >= redAboveWorkingDays)
    return 'The amber threshold must be lower than the red threshold.';
  return null;
}

/**
 * A threshold field's text as the API takes it: '' → null, a whole number → that number, anything else → NaN (which
 * `healthThresholdProblem` refuses with the range message, as the server refuses a value it cannot read).
 */
export function parseThreshold(text: string): number | null {
  const t = text.trim();
  if (t === '') return null;
  return /^-?\d+$/.test(t) ? Number(t) : Number.NaN;
}

/** "1 working day" / "10 working days". */
export function workingDays(n: number): string {
  return `${n} working day${n === 1 ? '' : 's'}`;
}
