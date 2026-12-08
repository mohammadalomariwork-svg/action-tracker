import { PlanningPeriod, PlanningPeriodInput, PlanningPeriodKind } from '../../models/planning-period.model';

/**
 * Client copy of the field rules of planning periods (WO-2026-12 F-4) — server
 * `PlanningPeriodRules.EnsureValid`. **Change both together.** The messages are the server's,
 * word for word. A period's dates need not be working days (it belongs to a calendar, not to a
 * workspace). The server alone checks the calendar (an active one, or the one it already has).
 */
export const PLANNING_PERIOD_NAME_MAX = 100;

export const PLANNING_PERIOD_NAME_REQUIRED = 'Name is required.';
export const PLANNING_PERIOD_NAME_TOO_LONG = 'Name must be 100 characters or fewer.';
export const PLANNING_PERIOD_DATES_REQUIRED = 'Start and end dates are required.';
export const PLANNING_PERIOD_END_BEFORE_START = 'The end date must be on or after the start date.';

/** The form; dates `yyyy-MM-dd` or ''; calendar '' = every calendar. */
export interface PlanningPeriodFormValues {
  name: string;
  startDate: string;
  endDate: string;
  kind: PlanningPeriodKind;
  workCalendarId: string;
  isActive: boolean;
}

export const EMPTY_PLANNING_PERIOD_FORM: PlanningPeriodFormValues = {
  name: '',
  startDate: '',
  endDate: '',
  kind: 'freeze',
  workCalendarId: '',
  isActive: true,
};

/** What the server would refuse (400), in the server's words and order (it stops at the first). */
export function planningPeriodProblems(form: PlanningPeriodFormValues): string[] {
  const problems: string[] = [];
  const name = form.name.trim();
  if (!name) problems.push(PLANNING_PERIOD_NAME_REQUIRED);
  else if (name.length > PLANNING_PERIOD_NAME_MAX) problems.push(PLANNING_PERIOD_NAME_TOO_LONG);
  if (!form.startDate || !form.endDate) problems.push(PLANNING_PERIOD_DATES_REQUIRED);
  else if (form.endDate < form.startDate) problems.push(PLANNING_PERIOD_END_BEFORE_START);
  return problems;
}

/** The form of a stored period. */
export function planningPeriodForm(p: PlanningPeriod): PlanningPeriodFormValues {
  return {
    name: p.name,
    startDate: p.startDate,
    endDate: p.endDate,
    kind: p.kind,
    workCalendarId: p.workCalendarId ?? '',
    isActive: p.isActive,
  };
}

/** The POST / PUT body (every field — the PUT replaces them all). */
export function toPlanningPeriodInput(form: PlanningPeriodFormValues): PlanningPeriodInput {
  return {
    name: form.name.trim(),
    startDate: form.startDate || null,
    endDate: form.endDate || null,
    kind: form.kind,
    workCalendarId: form.workCalendarId || null,
    isActive: form.isActive,
  };
}

/** Planning periods a project Gantt shades: Freeze only (Information periods are for the roadmap). */
export function isShadedOnGantt(kind: PlanningPeriodKind): boolean {
  return kind === 'freeze';
}
