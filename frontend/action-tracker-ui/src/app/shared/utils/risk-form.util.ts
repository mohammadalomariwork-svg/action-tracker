/**
 * WO-2026-11 P-5 — client copies of two server rules of the risk register
 * (**change both together**):
 *
 * 1. `CreateProjectRiskDtoValidator`: a new risk's due date must be later than the
 *    server's UTC clock (`DueDate > DateTime.UtcNow`). The form sends a plain date,
 *    which the API reads as midnight UTC, so a date is accepted exactly when it is
 *    after today's UTC date. The update validator has no such rule.
 * 2. `ProjectRiskService.UpdateAsync` copies the request's `ClosedDate` onto the risk
 *    and only sets / clears it when the status enters / leaves Closed. A PUT without
 *    it therefore wiped the closed date of a risk that stays Closed (e.g. a typo
 *    fixed), so the form sends the stored one back in that case.
 */

/** The server's wording (`DueDate must be in the future.`), as a sentence. */
export const RISK_DUE_DATE_PAST_MESSAGE = 'The due date must be in the future.';

/** `yyyy-MM-dd` of a UTC calendar day. */
function utcDay(d: Date): string {
  return d.toISOString().slice(0, 10);
}

/** The first due date the server accepts for a new risk: the UTC day after `now`. */
export function firstAcceptedNewRiskDueDate(now: Date = new Date()): string {
  const next = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate() + 1));
  return utcDay(next);
}

/**
 * The problem with a new risk's due date (`yyyy-MM-dd`, empty = none), or null.
 * Only for a create: an edit keeps any due date, as the server does.
 */
export function newRiskDueDateProblem(value: string | null | undefined, now: Date = new Date()): string | null {
  const v = (value ?? '').trim();
  if (!v) return null;
  return v < firstAcceptedNewRiskDueDate(now) ? RISK_DUE_DATE_PAST_MESSAGE : null;
}

/**
 * The `closedDate` an edit sends: the stored one, unchanged, while the risk was and stays
 * Closed; otherwise nothing (the server sets it on entering Closed and clears it on leaving).
 */
export function closedDateToKeep(
  stored: { status: string; closedDate?: string | null } | null | undefined,
  newStatus: string,
): string | undefined {
  if (!stored?.closedDate) return undefined;
  return stored.status === 'Closed' && newStatus === 'Closed' ? stored.closedDate : undefined;
}
