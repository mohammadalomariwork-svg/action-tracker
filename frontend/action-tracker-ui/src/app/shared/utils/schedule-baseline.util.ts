/**
 * WO-2026-11 P-4b (AM-6) — client side of the baseline rules.
 *
 *  - Labels for baseline variance and schedule changes.
 *  - `reasonRequiredForProjectEnd` is the client copy of the server's D3 check in
 *    `ProjectService.UpdateAsync` (`ScheduleChangeLog.ReasonRequiredForLaterEnd`):
 *    after the baseline, moving a project's planned end later needs a reason.
 *    **Change both together.**
 *  - Who may change planned dates is never decided here: the screens follow the
 *    server's `plannedDatesFrozen` / `canRequestDateChange` flags.
 */

/** Same limit as the server (`ScheduleChangeLog.ReasonMaxLength`). */
export const SCHEDULE_REASON_MAX = 1000;

/** The server's D3 message (`ScheduleChangeLog.ReasonRequiredForLaterEnd`). */
export const REASON_REQUIRED_FOR_LATER_END =
  "Give a reason for the schedule change: the project's planned end moves later than it was.";

export const ADDED_AFTER_APPROVAL = 'Added after approval';

/** The calendar day of a wire date ('yyyy-MM-dd…'); '' for none. */
export function dayOf(value: string | null | undefined): string {
  return value ? String(value).substring(0, 10) : '';
}

/** True when the start or the end changes by calendar day. */
export function plannedDatesChanged(
  original: { start?: string | null; end?: string | null },
  current: { start?: string | null; end?: string | null },
): boolean {
  return dayOf(original.start) !== dayOf(current.start) || dayOf(original.end) !== dayOf(current.end);
}

/** D3 (client copy): a baselined project whose planned end moves later needs a reason. */
export function reasonRequiredForProjectEnd(
  hasBaseline: boolean | null | undefined, originalEnd: string | null | undefined, newEnd: string | null | undefined,
): boolean {
  const before = dayOf(originalEnd);
  const after = dayOf(newEnd);
  return !!hasBaseline && !!before && !!after && after > before;
}

/** The reason as sent: trimmed, or undefined (left out of the body) when blank. */
export function scheduleReasonValue(reason: string | null | undefined): string | undefined {
  const trimmed = (reason ?? '').trim();
  return trimmed ? trimmed : undefined;
}

/** The problem with a typed reason, in the server's wording; null when fine. */
export function scheduleReasonProblem(reason: string | null | undefined, required: boolean): string | null {
  const trimmed = (reason ?? '').trim();
  if (required && !trimmed) return REASON_REQUIRED_FOR_LATER_END;
  if (trimmed.length > SCHEDULE_REASON_MAX) return 'The reason for the schedule change can be at most 1000 characters.';
  return null;
}

/** "5 days late" / "On the baseline" / "2 days early" against the baseline; null without one. */
export function baselineVarianceLabel(days: number | null | undefined): string | null {
  if (days === null || days === undefined) return null;
  if (days === 0) return 'On the baseline';
  const n = Math.abs(days);
  return `${n} ${n === 1 ? 'day' : 'days'} ${days > 0 ? 'late' : 'early'}`;
}

/** Tone for styling: late, or ok (on the baseline / early); null without a variance. */
export function baselineVarianceTone(days: number | null | undefined): 'late' | 'ok' | null {
  if (days === null || days === undefined) return null;
  return days > 0 ? 'late' : 'ok';
}

/** A shift of a date in a schedule change: "+5 days", "−3 days", "unchanged". */
export function shiftLabel(days: number | null | undefined): string {
  if (days === null || days === undefined || days === 0) return 'unchanged';
  const n = Math.abs(days);
  return `${days > 0 ? '+' : '−'}${n} ${n === 1 ? 'day' : 'days'}`;
}

/** Why a schedule change happened, for the list. */
export function scheduleCauseLabel(cause: string | null | undefined): string | null {
  switch (cause) {
    case 'approvedRequest': return 'Approved date-change request';
    case 'followsProject':  return "Followed the project's dates";
    case 'widenedForItem':  return 'Widened to hold an action item';
    case 'followsMilestone': return 'Moved with its milestone';   // WO-2026-11 P-3 (item 7)
    default:                return null;
  }
}

export function recordTypeLabel(type: string | null | undefined): string {
  switch (type) {
    case 'project':    return 'Project';
    case 'milestone':  return 'Milestone';
    case 'actionItem': return 'Action item';
    default:           return 'Record';
  }
}
