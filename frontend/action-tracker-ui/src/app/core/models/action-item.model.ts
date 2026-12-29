export enum ActionStatus {
  ToDo = 1,
  InProgress = 2,
  InReview = 3,
  Done = 4,
  Overdue = 5,
  Deferred = 6,
  Cancelled = 7
}

export enum ActionPriority {
  Low = 1,
  Medium = 2,
  High = 3,
  Critical = 4
}

/**
 * How the API writes an action item's status: the enum's camelCase name, with the number
 * in `statusCode`. Compare `statusCode` with `ActionStatus`, never `status`.
 */
export type ActionStatusName =
  'toDo' | 'inProgress' | 'inReview' | 'done' | 'overdue' | 'deferred' | 'cancelled';

/** As {@link ActionStatusName}, for `priority` / `priorityCode`. */
export type ActionPriorityName = 'low' | 'medium' | 'high' | 'critical';

/**
 * Where an action item came from (WO-2026-12 F-5). The API writes the camelCase name in
 * `source`, the number in `sourceCode` and the label in `sourceLabel`; requests may send
 * either the name or the number. Rules in `action-source.util.ts`.
 */
export enum ActionSource {
  Manual = 0,
  Meeting = 1,
  Email = 2,
  ProjectMilestone = 3,
}

/** As {@link ActionStatusName}, for `source` / `sourceCode`. */
export type ActionSourceName = 'manual' | 'meeting' | 'email' | 'projectMilestone';

export interface AssigneeInfo {
  userId: string;
  fullName: string;
  email: string;
}

export interface EscalationInfo {
  id: string;
  explanation: string;
  escalatedByUserId: string;
  escalatedByName: string;
  createdAt: string;
}

/** A tag on an action item (WO-2026-11 A-5) — always of the item's own workspace. */
export interface TagInfo {
  id: string;
  name: string;
}

export interface ActionItem {
  id: string;
  actionId: string;
  title: string;
  description: string;
  workspaceId: string;
  workspaceTitle: string;
  projectId: string | null;
  projectName: string | null;
  milestoneId: string | null;
  milestoneName: string | null;
  isStandalone: boolean;
  assignees: AssigneeInfo[];
  priority: ActionPriorityName;
  priorityCode: ActionPriority;
  priorityLabel: string;
  status: ActionStatusName;
  statusCode: ActionStatus;
  statusLabel: string;
  /** Planned start. */
  startDate: string | null;
  /** Planned end. */
  dueDate: string;
  /** Actual start (WO-2026-11 A-1): set on the first move into In Progress; editable. */
  actualStartDate: string | null;
  /** Actual end (WO-2026-11 A-1): set on the move into Done, cleared when the item leaves Done. */
  actualEndDate: string | null;
  /** Actual end minus planned end in calendar days (positive = late); null without an actual end. */
  actualEndVarianceDays: number | null;
  /** WO-2026-11 P-4b: planned start when the project got its baseline (approval / operational submit). */
  baselineStartDate?: string | null;
  /** P-4b: planned end at the baseline; null = no baseline. */
  baselineDueDate?: string | null;
  /** P-4b: a project item added after the project's baseline ("added after approval") — no variance. */
  addedAfterBaseline?: boolean;
  /** P-4b: planned start − baseline start, calendar days (positive = later). */
  plannedStartBaselineVarianceDays?: number | null;
  /** P-4b: planned end − baseline end, calendar days (positive = late). */
  plannedEndBaselineVarianceDays?: number | null;
  /** P-4b: actual end − baseline end, calendar days (positive = late); null without an actual end. */
  actualEndBaselineVarianceDays?: number | null;
  progress: number;
  isEscalated: boolean;
  /** WO-2026-12 F-5: where the item came from; existing items read Manual. */
  source: ActionSourceName;
  sourceCode: ActionSource;
  /** "Manual", "Meeting", "E-mail" or "Project milestone". */
  sourceLabel: string;
  /** F-5: e.g. "MoM 03-Nov" (≤ 200 characters); absent when none. */
  sourceReference?: string | null;
  /** F-5: the day of the meeting or e-mail; absent when none. */
  sourceDate?: string | null;
  /** Live sub-items (WO-2026-11 A-2) — shown as "x of y done"; never counted as action items. */
  subItemCount: number;
  /** Live sub-items marked done. */
  subItemDoneCount: number;
  /** How many of the sub-items the caller is assigned to; only from `getAssignedViaSubItems`. */
  mySubItemCount?: number | null;
  escalations: EscalationInfo[];
  /** Tags (WO-2026-11 A-5), sorted by name; empty while the tag tables are missing on the server. */
  tags: TagInfo[];
  /**
   * WO-2026-11 P-2: the caller may work on this item — edit, status, requests,
   * updates, files, sub-items. False for a viewer / sponsor, or a team member
   * on someone else's item.
   */
  canWork: boolean;
  /**
   * WO-2026-11 P-2b (fix 9): on a live item the delete would succeed, on a deleted
   * one the restore (the `ActionItems.Delete` / `Edit` permission is needed on top).
   * A project item: the caller manages the project and (WO-2026-11 P-4) it is
   * Draft, Active or On Hold; a standalone item: its creator, the workspace's
   * admins or an Admin.
   */
  canDelete?: boolean;
  /**
   * WO-2026-11 P-4: the caller may edit the item (Edit drawer, status) — `canWork`
   * and its project accepts it: Draft, Active or On Hold (on a Cancelled project an
   * open item may only be closed). Sub-items, updates, files and the actual-dates
   * correction on a Done item still follow `canWork`.
   */
  canEdit?: boolean;
  /**
   * P-4, per caller since P-4b (AM-6): this caller cannot change the project item's
   * planned dates with an edit — Draft: whoever may edit it can; Active / On Hold: only
   * the project's managers; Pending Approval, Completed, Cancelled: nobody. Always
   * false for a standalone item. The date inputs are shown read-only.
   */
  plannedDatesFrozen?: boolean;
  /**
   * P-4b: a date-change request from this caller would be accepted — they may work on
   * the item, it is not Done / Deferred / Cancelled, its project is open and no request
   * is pending. The request option shows when the dates are frozen and this is true.
   */
  canRequestDateChange?: boolean;
  /**
   * WO-2026-11 P-2b (B4): the item is escalated and the caller may give direction
   * (its creator, a line manager of an assignee, or whoever manages it). Only on
   * GET by id; absent on lists.
   */
  canGiveDirection?: boolean | null;
  /**
   * WO-2026-11 P-2: the caller reaches this item only through a role on its
   * project — it cannot be moved, its tags are read-only (D5) and the
   * workspace itself cannot be opened.
   */
  viaProjectRole: boolean;
  /** WO-2026-16 SW-2b: false when its workspace is not in the caller's workspace list (left out otherwise): no link to it, and its own routes answer 404. */
  inWorkspaceList?: boolean | null;
  createdAt: string;
  updatedAt: string;
  daysUntilDue: number;
  /**
   * The dashboards' rules (ActionItemRules, DashboardRules.cs), set by the API — read these, never
   * work them out from the status. `isOpen`: To Do, In Progress, In Review or Overdue (not Done,
   * Deferred or Cancelled). `isOverdue`: open and flagged Overdue or past its planned end (not on
   * its due day).
   */
  isOpen: boolean;
  isOverdue: boolean;
  isDeleted: boolean;
}

export interface ActionItemCreate {
  title: string;
  description: string;
  workspaceId: string;
  projectId?: string;
  milestoneId?: string;
  /** Ignored by the server, which sets it from the project link (WO-2026-11 A-1b). */
  isStandalone?: boolean;
  assigneeIds: string[];
  priority: ActionPriority;
  status: ActionStatus;
  /** Planned start ('yyyy-MM-dd'). */
  startDate: string | null;
  /** Planned end ('yyyy-MM-dd'). */
  dueDate: string;
  progress: number;
  isEscalated?: boolean;
  escalationExplanation?: string;
  /**
   * Tag names (WO-2026-11 A-5), looked up in or added to the item's workspace.
   * On create: optional. On edit: replaces the tags (`[]` removes them all);
   * leave it out to keep them — build it with `tagsPatch`. Rules in
   * `tag-rules.util.ts` (10 tags, 30 characters, no commas).
   */
  tags?: string[];
  /**
   * WO-2026-12 F-5: where the item came from (missing = Manual on create, keep on edit);
   * the number, as `ActionSource`. Build edit fields with `actionSourcePatch`.
   */
  source?: ActionSource;
  /** F-5: ≤ 200 characters; on edit a blank value removes it, missing keeps it. */
  sourceReference?: string;
  /** F-5: 'yyyy-MM-dd', not after today (the workspace calendar's time zone). */
  sourceDate?: string;
}

/**
 * PUT payload. Only supplied fields change. Actual dates (WO-2026-11 A-1) are
 * not frozen, not sent for approval and not checked against the calendar; a
 * Done item accepts a payload that carries nothing but actual dates.
 * There is no isStandalone: it follows the project link and changes only when
 * projectId does (WO-2026-11 A-1b). Build edit bodies with `toActionItemUpdate`.
 */
export interface ActionItemUpdate extends Partial<Omit<ActionItemCreate, 'isStandalone'>> {
  /** 'yyyy-MM-dd'; any day up to today. */
  actualStartDate?: string;
  /** True clears the actual start (cannot be combined with actualStartDate). */
  clearActualStartDate?: boolean;
  /** 'yyyy-MM-dd'; only when the item is or becomes Done in this save. */
  actualEndDate?: string;
  /**
   * WO-2026-11 P-4b: optional reason kept with the schedule change when this save
   * changes the planned dates of an item whose project has a baseline (≤ 1000 characters).
   */
  scheduleChangeReason?: string;
  /** WO-2026-12 F-5: true removes the source date (cannot be combined with sourceDate). */
  clearSourceDate?: boolean;
}

export interface AssignableUser {
  userId: string;
  userName: string;
  email: string;
  orgUnitName?: string | null;
  sources: ('Admin' | 'Member' | 'ProjectManager')[];
}

export interface ActionItemMyStats {
  totalCount: number;
  criticalCount: number;
  inProgressCount: number;
  completedCount: number;
  overdueCount: number;
  completionRate: number;
  onTimeCompletionRate: number;
}

export interface ActionItemFilter {
  status?: ActionStatus;
  priority?: ActionPriority;
  assigneeId?: string;
  workspaceId?: string;
  projectId?: string;
  milestoneId?: string;
  isStandalone?: boolean;
  searchTerm?: string;
  pageNumber: number;
  pageSize: number;
  sortBy: string;
  sortDescending: boolean;
  includeDeleted?: boolean;

  // Dashboard drill-down filters — the server applies the same definitions
  // the dashboards count by, so a list matches the chart segment it came from.
  /** Only items that still need work. */
  openOnly?: boolean;
  /** Only open items flagged Overdue or past their due date. */
  overdueOnly?: boolean;
  isEscalated?: boolean;
  /** overdue | next7 | next30 | later */
  dueBucket?: string;
  /** 0-7 | 8-30 | 31-90 | 90+ (days since creation) */
  ageBucket?: string;
  /** WO-2026-12 W-1: the office ageing windows 0-7 | 8-30 | 31-60 | 60+ (days since creation, open items). */
  officeAgeBucket?: string;
  /** WO-2026-12 W-4: actual end from / to these days (yyyy-MM-dd, both inclusive) — one week of "closed per week". */
  actualEndFrom?: string;
  actualEndTo?: string;
  /** Tag filter (WO-2026-11 A-5): items with any of these tag ids. Needs ActionItems.View. */
  tagIds?: string[];
  /** WO-2026-12 F-5: only items of this source. */
  source?: ActionSource;
  /**
   * WO-2026-12 F-5 (AM-2): only the office actions of this office workspace — created by a
   * holder of the VP role who is an admin or member of it, inside its scope. Only narrows; a
   * workspace the caller cannot open matches nothing.
   */
  createdByOfficeOf?: string;
}
