import { ActionPriority } from '../../core/models/action-item.model';
import { CommitteeInboxConvert, CommitteeInboxItem, CommitteeOrigin } from '../../models/committee-inbox.model';
import { cleanTags } from './tag-rules.util';

/**
 * WO-2026-15 CM-2 — what the committee inbox's screens show and send. The rules themselves are the server's
 * (`CommitteeInboxRules`, CM-1); the two client copies here are named as such: **change both together**.
 */

/** Client copy of `CommitteeInboxRules.DismissReasonMaxLength` — change both together. */
export const DISMISS_REASON_MAX = 200;

/** The rows a section shows in full; above this it is a one-line banner until opened (WO-2026-15 CM-2). */
export const INBOX_EXPANDED_UP_TO = 5;

/**
 * The source date the server records for the item: the meeting's date unless it is after today in the workspace
 * calendar's time zone (then none). Client copy of `CommitteeInboxRules.SourceDate` — **change both together**. Only
 * shown (read-only): the server sets the source.
 */
export function committeeSourceDate(meetingDate: string | null | undefined, today: string): string {
  const day = meetingDate ? meetingDate.slice(0, 10) : '';
  return day && day <= today ? day : '';
}

/** "Meeting 12", or null when the committees system sent no number. */
export function meetingLabel(row: Pick<CommitteeInboxItem | CommitteeOrigin, 'meetingNumber'>): string | null {
  const n = row.meetingNumber?.trim();
  return n ? `Meeting ${n}` : null;
}

/** "Action 3", or null. */
export function actionLabel(row: Pick<CommitteeInboxItem | CommitteeOrigin, 'actionNumber'>): string | null {
  const n = row.actionNumber?.trim();
  return n ? `Action ${n}` : null;
}

/** The form's values when it is saved. `''` = not chosen. */
export interface CommitteeConvertForm {
  kind: 'workspace' | 'project';
  workspaceId: string;
  projectId: string;
  /** `''` = the project's General milestone (made by the server when needed). */
  milestoneId: string;
  title: string;
  description: string;
  startDate: string;
  dueDate: string;
  priority: ActionPriority;
  /** Assignees besides the caller (the server always adds the caller). */
  otherAssigneeIds: readonly string[];
  tags: readonly string[];
}

/**
 * The convert body: a workspace **or** a project (+ a named milestone), never both; the caller left out of the other
 * assignees (the server adds them first); no tags key when there are none; an empty start = null. The source is not
 * sent — the server sets it.
 */
export function committeeConvertBody(form: CommitteeConvertForm, myUserId: string): CommitteeInboxConvert {
  const me = myUserId.toLowerCase();
  const others = [...new Set(form.otherAssigneeIds.filter(id => id && id.toLowerCase() !== me))];
  const tags = cleanTags(form.tags);
  const where = form.kind === 'project'
    ? { projectId: form.projectId, ...(form.milestoneId ? { milestoneId: form.milestoneId } : {}) }
    : { workspaceId: form.workspaceId };
  return {
    ...where,
    title: form.title.trim(),
    description: form.description,
    startDate: form.startDate || null,
    dueDate: form.dueDate,
    priority: Number(form.priority) as ActionPriority,
    assigneeIds: others,
    ...(tags.length ? { tags } : {}),
  };
}
