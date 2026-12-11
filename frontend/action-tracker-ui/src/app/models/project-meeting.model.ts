/**
 * The meetings of a project, read from uploaded minutes (WO-2026-14 MM-2 API, MM-4 screen) —
 * `/api/projects/{projectId}/meetings`, as the API writes them (enums as camelCase names, dates
 * `yyyy-MM-dd`, times `…Z`, null properties left out).
 *
 * Every text that comes from the minutes (title, number, location, summary, names …) is plain
 * text: it is bound as text only, with `dir="auto"`, never as HTML.
 */

/** `ProjectMeetingStatus` as the API writes it. */
export type ProjectMeetingStatusName = 'processing' | 'readyForReview' | 'completed' | 'failed';

/** `ProjectMeetingActionState` as the API writes it. */
export type ProjectMeetingActionStateName = 'proposed' | 'skipped' | 'created';

/** `ActionPriority` as the API writes it. */
export type MeetingActionPriorityName = 'low' | 'medium' | 'high' | 'critical';

/** One meeting in the project's list (`ProjectMeetingSummaryDto`). */
export interface ProjectMeetingSummary {
  id: string;
  projectId: string;
  title: string;
  meetingNumber?: string;
  /** `yyyy-MM-dd` — a date without a time. */
  meetingDate?: string;
  status: ProjectMeetingStatusName;
  /** The application's sentence when the import failed — never the document service's own text. */
  failureMessage?: string;
  uploadedByUserId: string;
  uploadedByName: string;
  createdAt: string;
  readyAt?: string;
  completedAt?: string;
  /** While Processing: the document service's progress (missing until it says). */
  pagesDone?: number;
  pagesTotal?: number;
  proposedCount: number;
  createdCount: number;
  skippedCount: number;
  /** The stored minutes file (read through `/api/documents` with `Projects.View`). */
  documentId?: string;
  fileName?: string;
  /** The uploader of a failed import who may still import into the project. */
  canRetry: boolean;
  /** Whoever manages the project. */
  canDelete: boolean;
}

/** `GET …/meetings` (`ProjectMeetingListDto`). */
export interface ProjectMeetingList {
  items: ProjectMeetingSummary[];
  /** Manages the project while it accepts items (the feature being on is `GET /api/document-ai/status`). */
  canImport: boolean;
  /** Why a manager cannot import now (the project is closed). */
  closedReason?: string;
}

export interface MeetingAttendee {
  employeeNumber?: string;
  name?: string;
  title?: string;
  department?: string;
  role?: string;
  votingStatus?: string;
  isGuest: boolean;
  isPresent: boolean;
}

export interface MeetingAgendaItem {
  itemNumber?: string;
  title?: string;
  presenter?: string;
  itemType?: string;
  description?: string;
  wasDiscussed: boolean;
}

export interface MeetingDiscussionItem {
  itemNumber?: string;
  agendaItemNumber?: string;
  title?: string;
  category?: string;
  presenter?: string;
  discussionSummary?: string;
  /** 1 Approved, 2 Pending, 3 Returned, 4 Rejected, 5 none. */
  decision: number;
  decisionLabel: string;
  decisionDetails?: string;
}

export interface MeetingStatistics {
  attendees: number;
  present: number;
  absent: number;
  guests: number;
  agendaItems: number;
  agendaItemsDiscussed: number;
  discussionItems: number;
  decisions: number;
  actionItems: number;
}

/** One proposed action (`ProjectMeetingActionDto`) — MM-5 reviews them. */
export interface ProjectMeetingAction {
  id: string;
  sortOrder: number;
  extractedNumber?: string;
  extractedDescription?: string;
  extractedOwner?: string;
  extractedDueDate?: string;
  extractedStatus: number;
  extractedStatusLabel: string;
  extractedPriority?: string;
  extractedNotes?: string;
  relatedDiscussionItem?: string;
  title: string;
  description?: string;
  assigneeIds: string[];
  plannedStart?: string;
  plannedEnd?: string;
  priority: MeetingActionPriorityName;
  milestoneId?: string;
  state: ProjectMeetingActionStateName;
  createdActionItemId?: string;
  createdItemAt?: string;
  lastError?: string;
}

/** `GET …/meetings/{id}` and the 202 of upload / retry (`ProjectMeetingDetailDto`). */
export interface ProjectMeetingDetail extends ProjectMeetingSummary {
  meetingTime?: string;
  location?: string;
  duration?: string;
  nextMeetingDate?: string;
  summary?: string;
  isConfidentialInDocument: boolean;
  warning?: string;
  promptVersion: string;
  attendees: MeetingAttendee[];
  agendaItems: MeetingAgendaItem[];
  discussionItems: MeetingDiscussionItem[];
  statistics: MeetingStatistics;
  actions: ProjectMeetingAction[];
}

/** The `data` of an upload's 409 when the same file is already a meeting of the project (Q12). */
export interface ProjectMeetingDuplicate {
  meetingId: string;
  uploadedByName: string;
  uploadedAt: string;
}

// ── WO-2026-14 MM-5: review and convert (the MM-3 API) ───────────────────────────────────────────

/** A milestone a proposed action can be placed in (`MeetingReviewMilestoneDto`) — General first when the project has one. */
export interface MeetingReviewMilestone {
  id: string;
  milestoneCode: string;
  name: string;
  /** `yyyy-MM-dd`. */
  plannedStart: string;
  plannedDue: string;
  isGeneral: boolean;
}

/** One person the owner matcher offers (`OwnerCandidateDto`) — always someone of the reviewer's assignee pool. */
export interface MeetingOwnerCandidate {
  userId: string;
  userName: string;
  email: string;
}

/**
 * One part of the minutes' owner text (`OwnerSuggestionDto`): `match` = one person of the pool,
 * `candidates` = several fit (never pre-selected), `department` = a unit, not a person, `none` = nobody fits.
 */
export interface MeetingOwnerSuggestion {
  text: string;
  kind: 'match' | 'candidates' | 'none' | 'department';
  /** `email`, `name` or `attendee`. */
  matchedBy?: string;
  users: MeetingOwnerCandidate[];
}

export interface MeetingPossiblyTracked {
  actionItemId: string;
  actionItemCode: string;
  title: string;
}

/** What the server found on a row (`MeetingActionFlagsDto`); `blocked` = it cannot be ticked now. */
export interface MeetingActionFlags {
  needsDate: boolean;
  needsAssignee: boolean;
  assigneeNotInPool: boolean;
  /** The working-day rule's sentence for a planned date that is not a working day. */
  nonWorkingDate?: string;
  /** The nesting rule's sentence for dates outside the milestone. */
  outsideMilestone?: string;
  /** The milestone chosen is no longer one of the project's. */
  milestoneUnavailable?: string;
  pastDate: boolean;
  completedInMinutes: boolean;
  possiblyTracked?: MeetingPossiblyTracked;
  blocked: boolean;
}

/** A proposed action as the review shows it (`MeetingReviewActionDto`). */
export interface MeetingReviewAction extends ProjectMeetingAction {
  ownerSuggestions: MeetingOwnerSuggestion[];
  /** The matcher's suggestion — **not** an assignment: the row is assigned only once saved with them. */
  suggestedAssigneeIds: string[];
  flags: MeetingActionFlags;
  /** Proposed, not blocked, not completed in the minutes, not possibly tracked already. */
  startsTicked: boolean;
  createdActionItemCode?: string;
}

/** One person of the reviewer's assignee pool (`AssignableUserDto`). */
export interface MeetingAssignableUser {
  userId: string;
  userName: string;
  email: string;
  orgUnitName?: string;
  sources: string[];
}

/** `GET …/meetings/{id}/review` and the answer of every review write (`MeetingReviewDto`). */
export interface MeetingReview {
  meetingId: string;
  projectId: string;
  status: ProjectMeetingStatusName;
  title: string;
  meetingNumber?: string;
  meetingDate?: string;
  /** "MoM <number, else title>" — what each created item carries as its source reference. */
  sourceReference: string;
  /** Why the meeting's date cannot be the items' source date (missing, after today) — convert is refused while set. */
  sourceDateProblem?: string;
  /** Today in the workspace calendar's time zone, `yyyy-MM-dd`. */
  today: string;
  canEdit: boolean;
  canConvert: boolean;
  canComplete: boolean;
  canReopen: boolean;
  closedReason?: string;
  proposedCount: number;
  createdCount: number;
  skippedCount: number;
  milestones: MeetingReviewMilestone[];
  assignableUsers: MeetingAssignableUser[];
  actions: MeetingReviewAction[];
}

/** `PUT …/meetings/{id}` — the meeting's own fields (all three replaced). */
export interface MeetingReviewMeetingUpdate {
  title: string;
  meetingNumber: string | null;
  meetingDate: string | null;
}

/** `PUT …/meetings/{id}/actions/{actionId}` — the reviewer's fields, all replaced. */
export interface MeetingReviewActionUpdate {
  title: string;
  description: string | null;
  assigneeIds: string[];
  plannedStart: string | null;
  plannedEnd: string | null;
  /** `ActionPriority` as a number (Low 1 … Critical 4). */
  priority: number;
  milestoneId: string | null;
}

/** One row's outcome of a convert (`MeetingConvertRowDto`). */
export interface MeetingConvertRow {
  actionId: string;
  outcome: 'created' | 'refused';
  /** Created by an earlier press: answered as created, nothing made again. */
  alreadyCreated: boolean;
  actionItemId?: string;
  actionItemCode?: string;
  /** The web create route's status for a refusal. */
  status?: number;
  message?: string;
  /** The web create route's validation errors (field → texts). */
  errors?: Record<string, string[]>;
}

/** `POST …/meetings/{id}/convert` (`MeetingConvertResultDto`). */
export interface MeetingConvertResult {
  results: MeetingConvertRow[];
  created: number;
  refused: number;
  review: MeetingReview;
}

/** `GET /api/action-items/{id}/meeting` (`ActionItemMeetingDto`) — the meeting an item was created from. */
export interface ActionItemMeeting {
  actionItemId: string;
  meetingId: string;
  projectId: string;
  projectCode: string;
  projectName: string;
  title: string;
  meetingNumber?: string;
  meetingDate?: string;
  status: ProjectMeetingStatusName;
  actionNumber?: string;
  /** The server's link (`/projects/{id}?view=meetings&meeting={id}`). */
  url: string;
}
