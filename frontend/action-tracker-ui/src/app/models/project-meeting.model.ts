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
