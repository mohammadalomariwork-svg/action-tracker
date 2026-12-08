import { ProjectStatus } from '../../features/projects/models/project.models';

/**
 * A project's actual end date (2026-12-08) — client copy of the server's `ProjectActualDates`
 * (**change both together**). Dates are `yyyy-MM-dd` strings, today in the workspace calendar's
 * time zone (`todayInTimeZone`).
 *
 * - Moving a project into Completed sets the actual end to today unless the same save sends one.
 * - While Completed it can be changed; a save without it keeps the stored value.
 * - Only a Completed project has one. Not after today, not before the actual start.
 */
export const PROJECT_ACTUAL_END_ONLY_WHEN_COMPLETED = 'The actual end date can only be set on a Completed project.';

/** Under the field: what happens when it is left empty. */
export const PROJECT_ACTUAL_END_HINT =
  'Recorded when the project moves to Completed (today, unless you enter the day it ended).';

/** Under the disabled field on any other status. */
export const PROJECT_ACTUAL_END_LOCKED_HINT = 'Set when the project is completed.';

/** "2026-12-08T00:00:00.000Z" → "2026-12-08"; '' for nothing. */
export function toDay(value?: string | null): string {
  return value ? String(value).substring(0, 10) : '';
}

export interface ProjectActualEndInput {
  /** The status the form will save. */
  status: ProjectStatus | string | null | undefined;
  /** The status stored before the save. */
  previousStatus: ProjectStatus | string | null | undefined;
  /** The value in the form (`yyyy-MM-dd` or ''). */
  end: string;
  /** The stored value (`yyyy-MM-dd` or ''). */
  storedEnd: string;
  /** The actual start the form will save (`yyyy-MM-dd` or ''). */
  start: string;
  /** The stored actual start (`yyyy-MM-dd` or ''). */
  storedStart: string;
  /** Today as `yyyy-MM-dd` in the workspace calendar's time zone. */
  today: string;
}

/** The server's refusal for these values, in its wording, or null. */
export function projectActualEndProblem(v: ProjectActualEndInput): string | null {
  const completed = v.status === ProjectStatus.Completed;
  const supplied = v.end !== '' && v.end !== v.storedEnd ? v.end : '';
  if (supplied && !completed) return PROJECT_ACTUAL_END_ONLY_WHEN_COMPLETED;
  if (supplied && supplied > v.today) return `The actual end date (${supplied}) cannot be after today (${v.today}).`;
  if (!completed) return null;

  const movingIn = v.previousStatus !== ProjectStatus.Completed;
  const end = supplied || (movingIn ? v.today : v.storedEnd);
  const touched = supplied !== '' || movingIn || v.start !== v.storedStart;
  if (touched && end && v.start && end < v.start)
    return `The actual end date (${end}) cannot be before the actual start date (${v.start}).`;
  return null;
}

/**
 * The PUT part: `{ actualEndDate }` when the form changes it on a Completed project, else `{}`
 * (the server keeps what it has, and sets today on the move into Completed).
 */
export function projectActualEndPatch(
  status: ProjectStatus | string | null | undefined, storedEnd: string, end: string,
): { actualEndDate?: string } {
  return status === ProjectStatus.Completed && end !== '' && end !== storedEnd ? { actualEndDate: end } : {};
}
