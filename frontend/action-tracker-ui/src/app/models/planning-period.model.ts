/**
 * Planning periods (WO-2026-12 F-4) — `/api/planning-periods` (Admin Panel → Calendars →
 * Planning periods, the `Calendars` permissions) and `GET /api/projects/{id}/planning-periods`
 * (the project Gantt, `Projects.View`).
 *
 * A period is a named, inclusive range of days on one calendar or on every calendar. A Freeze
 * period is shaded on the project Gantt of every project whose workspace uses that calendar; an
 * Information period is not drawn there. Periods do not change working-day maths, and their own
 * dates need not be working days.
 *
 * Wire format: `startDate` / `endDate` are `yyyy-MM-dd`; `kind` is a camelCase string. The API
 * leaves null properties out. Names are plain text.
 */
export type PlanningPeriodKind = 'freeze' | 'information';

export const PLANNING_PERIOD_KINDS: readonly PlanningPeriodKind[] = ['freeze', 'information'];

export const PLANNING_PERIOD_KIND_LABELS: Readonly<Record<PlanningPeriodKind, string>> = {
  freeze: 'Freeze',
  information: 'Information',
};

export interface PlanningPeriod {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  kind: PlanningPeriodKind;
  /** Missing = every calendar. */
  workCalendarId?: string | null;
  workCalendarName?: string | null;
  /** The calendar it names was deleted: the period applies to nothing until the calendar is restored. */
  workCalendarDeleted: boolean;
  isActive: boolean;
  isDeleted: boolean;
  createdAt: string;
  createdBy?: string | null;
  updatedAt?: string | null;
  updatedBy?: string | null;
}

/** Body of `POST /api/planning-periods` and `PUT /api/planning-periods/{id}` (every field replaced). */
export interface PlanningPeriodInput {
  name: string;
  startDate: string | null;
  endDate: string | null;
  /** The API takes the name in any case ('Freeze' / 'freeze'). */
  kind: PlanningPeriodKind;
  /** Null = every calendar. */
  workCalendarId: string | null;
  isActive: boolean;
}

/** A period that applies to one project (the project Gantt). */
export interface ProjectPlanningPeriod {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  kind: PlanningPeriodKind;
}
