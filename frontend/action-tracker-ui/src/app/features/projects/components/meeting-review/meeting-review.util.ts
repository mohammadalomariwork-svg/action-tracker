/**
 * Pure helpers of the meeting review (WO-2026-14 MM-5). They decide nothing about a row: whether it
 * may be ticked or created is the server's (`flags.blocked`, `canConvert`, the convert answer) —
 * here its flags are only put into words, and a row editor's values into the PUT body.
 */
import { ActionPriority } from '../../../../core/models/action-item.model';
import {
  MeetingActionFlags, MeetingConvertRow, MeetingReviewAction, MeetingReviewActionUpdate, ProjectMeetingAction,
} from '../../../../models/project-meeting.model';
import { PersonOption } from '../../../../models/project-people.model';
import { toActionPriority } from '../../../../shared/utils/action-enum.util';

/** The list's filter. */
export type ReviewFilter = 'all' | 'proposed' | 'attention' | 'created' | 'skipped';

/** One open row editor's values (`''` = none). */
export interface RowDraft {
  title: string;
  description: string;
  assignees: PersonOption[];
  plannedStart: string;
  plannedEnd: string;
  priority: ActionPriority;
  milestoneId: string;
}

/** Someone saved on the row who is not in the reviewer's pool (the server flags `assigneeNotInPool`). */
export const OUTSIDE_POOL_NAME = 'Someone outside this project';

/** "Proposed action 3: <title>" — the name screen readers hear on every control of the row. */
export function rowName(a: Pick<ProjectMeetingAction, 'extractedNumber' | 'sortOrder' | 'title'>): string {
  const n = a.extractedNumber?.trim() || String(a.sortOrder);
  const title = a.title?.trim();
  return title ? `Proposed action ${n}: ${title}` : `Proposed action ${n}`;
}

/** The editor's starting values: the row as saved (never the suggestion). */
export function draftOf(a: MeetingReviewAction, pool: readonly PersonOption[]): RowDraft {
  return {
    title: a.title ?? '',
    description: a.description ?? '',
    assignees: a.assigneeIds.map(id => pool.find(o => o.userId === id) ?? { userId: id, fullName: OUTSIDE_POOL_NAME }),
    plannedStart: a.plannedStart ?? '',
    plannedEnd: a.plannedEnd ?? '',
    priority: toActionPriority(a.priority) ?? ActionPriority.Medium,
    milestoneId: a.milestoneId ?? '',
  };
}

/** The editor holds something the server does not have yet. */
export function draftChanged(a: MeetingReviewAction, d: RowDraft): boolean {
  const saved = draftOf(a, []);
  const ids = (list: readonly { userId: string }[]) => list.map(p => p.userId.toLowerCase()).sort().join(',');
  return d.title !== saved.title
    || d.description !== saved.description
    || ids(d.assignees) !== ids(saved.assignees)
    || d.plannedStart !== saved.plannedStart
    || d.plannedEnd !== saved.plannedEnd
    || d.priority !== saved.priority
    || d.milestoneId !== saved.milestoneId;
}

/** The PUT body: every field, as the server replaces them all. */
export function toActionUpdate(d: RowDraft): MeetingReviewActionUpdate {
  return {
    title: d.title,
    description: d.description.trim() ? d.description : null,
    assigneeIds: d.assignees.map(p => p.userId),
    plannedStart: d.plannedStart || null,
    plannedEnd: d.plannedEnd || null,
    priority: d.priority,
    milestoneId: d.milestoneId || null,
  };
}

/** Why a blocked row cannot be ticked, in words — from the server's flags only. */
export function needsText(f: MeetingActionFlags): string | null {
  if (!f.blocked) return null;
  const needs: string[] = [];
  if (f.needsAssignee) needs.push('an assignee');
  if (f.needsDate) needs.push('a planned end');
  if (f.assigneeNotInPool) needs.push('assignees who can be assigned in this project');
  if (f.nonWorkingDate) needs.push('planned dates on working days');
  if (f.outsideMilestone) needs.push('planned dates within its milestone');
  if (f.milestoneUnavailable) needs.push('another milestone');
  if (!needs.length) return 'Cannot be ticked yet: correct what is marked on this row.';
  const words = needs.length === 1 ? needs[0] : `${needs.slice(0, -1).join(', ')} and ${needs[needs.length - 1]}`;
  return `Cannot be ticked yet — needs ${words}.`;
}

/**
 * The server's reason a row was not created, shown once: this session's convert answer (its field
 * errors, else its message), else — when none — the reason the server stored on the row.
 */
export function convertReason(a: Pick<MeetingReviewAction, 'state' | 'lastError'>, result?: MeetingConvertRow): string | null {
  if (result) {
    if (result.outcome !== 'refused') return null;
    const texts = [...new Set(Object.values(result.errors ?? {}).flat().map(t => t.trim()).filter(Boolean))];
    return texts.length ? texts.join(' ') : result.message ?? 'The action item was not created.';
  }
  return a.state === 'proposed' && a.lastError ? a.lastError : null;
}
