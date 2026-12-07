import {
  ProjectStatusUpdateInput, STATUS_UPDATE_SHORT_TEXT_MAX, STATUS_UPDATE_TEXT_MAX,
} from '../../models/project-status-update.model';

/**
 * WO-2026-12 F-2 — client copy of the server's `ProjectStatusUpdateFieldRules`
 * (`Features/ProjectStatusUpdates/Validators`) and of the service's report-date check:
 * Done, Next and Blockers at most 4,000 characters, Headline issue and Ask of the sponsor
 * at most 200 (after trimming), text in at least one of the five, a report date that is
 * not after today in the workspace calendar's time zone. Same wording as the server.
 * **Change both together.** The server checks every save regardless.
 */
export type StatusUpdateTextField = 'done' | 'next' | 'blockers' | 'headlineIssue' | 'askOfSponsor';

export interface StatusUpdateFieldDef {
  key: StatusUpdateTextField;
  label: string;
  max: number;
  multiline: boolean;
  placeholder: string;
}

/** The five texts in the order the form and the entries show them. */
export const STATUS_UPDATE_FIELDS: readonly StatusUpdateFieldDef[] = [
  { key: 'done',          label: 'Done',               max: STATUS_UPDATE_TEXT_MAX,       multiline: true,  placeholder: 'What was achieved since the last update?' },
  { key: 'next',          label: 'Next',               max: STATUS_UPDATE_TEXT_MAX,       multiline: true,  placeholder: 'What happens next?' },
  { key: 'blockers',      label: 'Blockers',           max: STATUS_UPDATE_TEXT_MAX,       multiline: true,  placeholder: 'What is in the way?' },
  { key: 'headlineIssue', label: 'Headline issue',     max: STATUS_UPDATE_SHORT_TEXT_MAX, multiline: false, placeholder: 'The one issue to know about' },
  { key: 'askOfSponsor',  label: 'Ask of the sponsor', max: STATUS_UPDATE_SHORT_TEXT_MAX, multiline: false, placeholder: 'What the sponsor should do' },
];

export const STATUS_UPDATE_EMPTY_MESSAGE =
  'A status update needs text in at least one of Done, Next, Blockers, Headline issue or Ask of the sponsor.';
export const STATUS_UPDATE_DATE_REQUIRED_MESSAGE = 'Report date is required.';

/** The server's `TooLongMessage` (`{max:N0}` → "4,000"). */
export function statusUpdateTooLongMessage(field: string, max: number): string {
  return `${field} must not exceed ${max.toLocaleString('en-US')} characters.`;
}

/** The service's message for a report date after today. */
export function statusUpdateFutureDateMessage(today: string): string {
  return `The report date cannot be after today (${today}).`;
}

/** Trimmed length — what the server counts. */
export function trimmedLength(value: string | null | undefined): number {
  return (value ?? '').trim().length;
}

/**
 * Every problem of the form, in the server's order (lengths, then "no text"), report date
 * first. `today` is `yyyy-MM-dd` (`todayInTimeZone`). Empty = may be saved.
 */
export function statusUpdateProblems(input: ProjectStatusUpdateInput, today: string): string[] {
  const problems: string[] = [];
  if (!input.reportDate) problems.push(STATUS_UPDATE_DATE_REQUIRED_MESSAGE);
  else if (input.reportDate > today) problems.push(statusUpdateFutureDateMessage(today));
  for (const f of STATUS_UPDATE_FIELDS) {
    if (trimmedLength(input[f.key]) > f.max) problems.push(statusUpdateTooLongMessage(f.label, f.max));
  }
  if (STATUS_UPDATE_FIELDS.every(f => trimmedLength(input[f.key]) === 0)) problems.push(STATUS_UPDATE_EMPTY_MESSAGE);
  return problems;
}

/** The body sent to the API: trimmed texts, empty ones as null. */
export function toStatusUpdateInput(reportDate: string, texts: Record<StatusUpdateTextField, string>): ProjectStatusUpdateInput {
  const t = (v: string) => (v ?? '').trim() || null;
  return {
    reportDate,
    done: t(texts.done),
    next: t(texts.next),
    blockers: t(texts.blockers),
    headlineIssue: t(texts.headlineIssue),
    askOfSponsor: t(texts.askOfSponsor),
  };
}

/** "today" / "yesterday" / "N days ago" for the server's `daysSinceStatusUpdate`. */
export function daysAgoLabel(days: number | null | undefined): string | null {
  if (days === null || days === undefined) return null;
  if (days <= 0) return 'today';
  if (days === 1) return 'yesterday';
  return `${days} days ago`;
}
