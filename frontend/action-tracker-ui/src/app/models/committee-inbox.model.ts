import { ActionItem, ActionPriority, ActionPriorityName } from '../core/models/action-item.model';

/**
 * WO-2026-15 CM-1 / CM-2 — the committee inbox: the committee actions the committees management system sent to the
 * signed-in person (`CommitteeInboxController`). The API leaves null properties out; dates are date-only values sent
 * as midnight UTC (`yyyy-MM-ddT00:00:00.000Z`) — show them with the `'UTC'` time zone. Every text is plain text from
 * another system: show it as text (with `dir="auto"`), never as HTML.
 */

/** One open committee action addressed to the caller (`CommitteeInboxItemDto`). */
export interface CommitteeInboxItem {
  /** The address of convert and dismiss. */
  inboxId: number;
  /** The committees system's own id of the action. */
  committeeActionId: number;
  committeeCode: string;
  committeeName: string;
  meetingNumber?: string;
  /** Date only. */
  meetingDate: string;
  actionNumber?: string;
  /** The owner's name as the committees system wrote it. */
  actionOwner?: string;
  /** Their status word, as sent. */
  statusName?: string;
  /** Their priority word, as sent. */
  priority?: string;
  /** Date only. */
  dueDate?: string;
  /** The day the committees system sent it (date only). */
  receivedDate: string;
  /** The action's whole text (line breaks `\n`). */
  text: string;
  /** The text's first line, at most 255 characters — the Create form's title. */
  suggestedTitle: string;
  /** The text cut to the item's 5,000 characters, with a note of what was left out. */
  suggestedDescription: string;
  /** True when `suggestedDescription` leaves part of the text out. */
  descriptionCut: boolean;
  /** Their priority word as ours, when it is one. */
  suggestedPriority?: ActionPriorityName;
  /** The source reference the action item will get (source Meeting). */
  sourceReference: string;
}

/** `GET /api/committee-inbox?page=&pageSize=` — newest first (`CommitteeInboxPageDto`). */
export interface CommitteeInboxPage {
  items: CommitteeInboxItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  /** False when the committees system's table cannot be read: the list is empty. */
  available: boolean;
}

/** `GET /api/committee-inbox/count` (`CommitteeInboxCountDto`). */
export interface CommitteeInboxCount {
  count: number;
  /** False when the committees system's table cannot be read: the count is 0. */
  available: boolean;
}

/**
 * The Create action body (`CommitteeInboxConvertDto`): a workspace (standalone item) **or** a project and optionally
 * one of its milestones. The caller is always an assignee; `assigneeIds` adds others from the place's pool. The source
 * (Meeting, the row's reference and meeting date) is set by the server.
 */
export interface CommitteeInboxConvert {
  workspaceId?: string;
  projectId?: string;
  milestoneId?: string;
  title: string;
  description: string;
  /** Planned start, `yyyy-MM-dd`, or null. */
  startDate: string | null;
  /** Planned end, `yyyy-MM-dd`. */
  dueDate: string;
  priority: ActionPriority;
  assigneeIds: string[];
  /** Tag names; left out when none. */
  tags?: string[];
}

/** 201 of convert (`CommitteeInboxConvertResultDto`): the item as `GET /api/action-items/{id}` answers it. */
export interface CommitteeInboxConvertResult {
  inboxId: number;
  actionItem: ActionItem;
}

/** `GET /api/action-items/{id}/committee-origin` (`CommitteeOriginDto`) — an item converted from the inbox. */
export interface CommitteeOrigin {
  actionItemId: string;
  committeeActionId: number;
  committeeCode: string;
  committeeName: string;
  meetingNumber?: string;
  /** Date only. */
  meetingDate: string;
  actionNumber?: string;
}

/** Where a committee action may become an action item: the inbox's own target routes answer with O-1's shapes. */
export type {
  MilestoneTarget, ProjectTarget, ProjectTargetMilestones, ProjectTargetPage, WorkspaceTarget,
} from '../features/outlook-addin/models/outlook-addin.models';
