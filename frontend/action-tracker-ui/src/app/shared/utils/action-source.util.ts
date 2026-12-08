/**
 * Where an action item came from (WO-2026-12 F-5) — client copy of the server's
 * `ActionItemSourceRules`. **Change both together.**
 *
 *  - Source: Manual, Meeting, E-mail or Project milestone; missing on create = Manual.
 *  - Reference ("MoM 03-Nov"): trimmed, at most 200 characters; blank = none.
 *  - Source date: the day of the meeting or e-mail, not after today in the workspace
 *    calendar's time zone; outside the working-day rule and the date workflows.
 *  - On edit only the changed fields are sent; a blank reference removes it, a blank
 *    date is sent as `clearSourceDate`.
 *  - A new item created inside a named milestone from the Gantt starts as Project
 *    milestone, unless the user chooses otherwise.
 *
 * The server decides; this only warns before saving. Dates are `yyyy-MM-dd`.
 */

import {
  ActionItemCreate, ActionItemUpdate, ActionSource, ActionSourceName,
} from '../../core/models/action-item.model';

export const SOURCE_REFERENCE_MAX = 200;

export const SOURCE_REFERENCE_TOO_LONG = 'Source reference must not exceed 200 characters.';

export function sourceDateAfterTodayMessage(today: string): string {
  return `The source date cannot be after today (${today}).`;
}

/** The choices, in the server's order, with its labels (`ActionSource` descriptions). */
export const ACTION_SOURCE_OPTIONS: readonly { value: ActionSource; label: string }[] = [
  { value: ActionSource.Manual,           label: 'Manual' },
  { value: ActionSource.Meeting,          label: 'Meeting' },
  { value: ActionSource.Email,            label: 'E-mail' },
  { value: ActionSource.ProjectMilestone, label: 'Project milestone' },
];

const BY_NAME: Record<ActionSourceName, ActionSource> = {
  manual: ActionSource.Manual,
  meeting: ActionSource.Meeting,
  email: ActionSource.Email,
  projectMilestone: ActionSource.ProjectMilestone,
};

/** An API value (`sourceCode`, `source` name, or nothing) as `ActionSource`; Manual when missing or unknown. */
export function toActionSource(value: ActionSource | ActionSourceName | string | number | null | undefined): ActionSource {
  if (typeof value === 'number') return value in ActionSource ? value : ActionSource.Manual;
  if (typeof value === 'string') {
    if (value in BY_NAME) return BY_NAME[value as ActionSourceName];
    const n = Number(value);
    if (value.trim() !== '' && Number.isInteger(n) && n in ActionSource) return n;
  }
  return ActionSource.Manual;
}

export function actionSourceLabel(value: ActionSource | ActionSourceName | string | number | null | undefined): string {
  const source = toActionSource(value);
  return ACTION_SOURCE_OPTIONS.find(o => o.value === source)!.label;
}

/** The reference as the server stores it: trimmed, '' when blank. */
export function cleanSourceReference(value: string | null | undefined): string {
  return (value ?? '').trim();
}

/** The form's values. `date` is `yyyy-MM-dd` or ''. */
export interface ActionSourceForm {
  source: ActionSource;
  reference: string;
  date: string;
}

/** The stored values of an item (from the API), as a form. */
export function actionSourceFormOf(item: {
  sourceCode?: ActionSource | null; source?: ActionSourceName | string | null;
  sourceReference?: string | null; sourceDate?: string | null;
} | null | undefined): ActionSourceForm {
  return {
    source: toActionSource(item?.sourceCode ?? item?.source),
    reference: item?.sourceReference ?? '',
    date: item?.sourceDate ? item.sourceDate.slice(0, 10) : '',
  };
}

/** A new item's form: Manual, or Project milestone when `inNamedMilestone` (the Gantt rule). */
export function emptyActionSourceForm(inNamedMilestone = false): ActionSourceForm {
  return { source: inNamedMilestone ? ActionSource.ProjectMilestone : ActionSource.Manual, reference: '', date: '' };
}

/**
 * The first problem with the form, worded like the server's message, or null. Only a
 * changed date is checked (`originalDate`), as on the server.
 */
export function actionSourceProblem(form: ActionSourceForm, today: string, originalDate = ''): string | null {
  if (cleanSourceReference(form.reference).length > SOURCE_REFERENCE_MAX) return SOURCE_REFERENCE_TOO_LONG;
  if (form.date && form.date !== originalDate && form.date > today) return sourceDateAfterTodayMessage(today);
  return null;
}

/** The POST fields: only what differs from the defaults. */
export function actionSourceCreate(form: ActionSourceForm): Pick<ActionItemCreate, 'source' | 'sourceReference' | 'sourceDate'> {
  const fields: Pick<ActionItemCreate, 'source' | 'sourceReference' | 'sourceDate'> = {};
  if (form.source !== ActionSource.Manual) fields.source = form.source;
  const reference = cleanSourceReference(form.reference);
  if (reference) fields.sourceReference = reference;
  if (form.date) fields.sourceDate = form.date;
  return fields;
}

/**
 * The PUT fields: only what changed, as `tagsPatch`. A blanked reference is sent as ''
 * (the server removes it); a blanked date as `clearSourceDate`.
 */
export function actionSourcePatch(
  original: ActionSourceForm, form: ActionSourceForm,
): Pick<ActionItemUpdate, 'source' | 'sourceReference' | 'sourceDate' | 'clearSourceDate'> {
  const patch: Pick<ActionItemUpdate, 'source' | 'sourceReference' | 'sourceDate' | 'clearSourceDate'> = {};
  if (form.source !== original.source) patch.source = form.source;
  const before = cleanSourceReference(original.reference);
  const after = cleanSourceReference(form.reference);
  if (after !== before) patch.sourceReference = after;
  if (form.date !== original.date) {
    if (form.date) patch.sourceDate = form.date;
    else patch.clearSourceDate = true;
  }
  return patch;
}

/** The two Excel cells: the source's label and the reference ('' when none). */
export function actionSourceCells(item: {
  sourceCode?: ActionSource | null; source?: ActionSourceName | string | null; sourceLabel?: string | null;
  sourceReference?: string | null;
}): [string, string] {
  return [item.sourceLabel || actionSourceLabel(item.sourceCode ?? item.source), item.sourceReference ?? ''];
}
