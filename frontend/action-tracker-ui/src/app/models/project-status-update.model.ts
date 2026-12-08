/**
 * Project status updates (WO-2026-12 F-2) — `/api/projects/{id}/status-updates`.
 *
 * A draft is visible to its author only and can be edited, submitted or deleted by them.
 * Submit is one-way: a submitted update is read-only for every role (the API answers 409).
 * Writing needs `Projects.Edit` and the right to manage the project (`canWrite`); reading
 * needs `Projects.View` and a project the caller sees. "Request status update" asks the
 * project's managers for one (`canRequestStatusUpdate`), once per project in 24 hours.
 *
 * The API leaves null properties out, so every optional value may be missing.
 */
export type ProjectStatusUpdateStatus = 'draft' | 'submitted';

export interface ProjectStatusUpdate {
  id: string;
  projectId: string;
  /** The day the update reports on (UTC midnight; never after today). */
  reportDate: string;
  done?: string | null;
  next?: string | null;
  blockers?: string | null;
  headlineIssue?: string | null;
  askOfSponsor?: string | null;
  status: ProjectStatusUpdateStatus;
  isDraft: boolean;
  /** Missing while it is a draft. */
  submittedAt?: string | null;
  authorUserId: string;
  authorName: string;
  createdAt: string;
  updatedAt?: string | null;
  /** True only for the caller's own draft. */
  canEdit: boolean;
  /** Files attached to it (2026-12-08): added by the author while a draft, read-only once submitted. */
  documentCount: number;
}

export interface ProjectStatusUpdateRequestInfo {
  requestedAt: string;
  requestedByUserId: string;
  requestedByName: string;
}

/** The project's reporting state and the caller's rights — on every answer of the routes. */
export interface ProjectStatusUpdateState {
  projectId: string;
  /** When the last update was submitted; missing when there is none. */
  lastStatusUpdateAt?: string | null;
  /** Calendar days since then; missing when there is none. */
  daysSinceStatusUpdate?: number | null;
  /** Active / On Hold and nothing submitted for more than `staleAfterDays` days. */
  isStale: boolean;
  staleAfterDays: number;
  /** The last "Request status update", missing when nobody has asked. */
  lastRequest?: ProjectStatusUpdateRequestInfo | null;
  /** While a request made in the last 24 hours blocks a new one: when it may be made again. */
  nextRequestAllowedAt?: string | null;
  /** The caller may write updates (manages the project). */
  canWrite: boolean;
  /** The caller may press "Request status update" (sponsor, viewer or manager; Active / On Hold). */
  canRequestStatusUpdate: boolean;
}

/** Every submitted update (newest first) after the caller's own draft. */
export interface ProjectStatusUpdateList extends ProjectStatusUpdateState {
  submittedCount: number;
  draftCount: number;
  items: ProjectStatusUpdate[];
}

export interface ProjectStatusUpdateLatest extends ProjectStatusUpdateState {
  latest?: ProjectStatusUpdate | null;
}

/** The five texts and the report date; at least one text is required. */
export interface ProjectStatusUpdateInput {
  /** `yyyy-MM-dd`. */
  reportDate: string;
  done: string | null;
  next: string | null;
  blockers: string | null;
  headlineIssue: string | null;
  askOfSponsor: string | null;
}

/** A new update: a draft, or submitted straight away when `submit` is true. */
export interface ProjectStatusUpdateCreate extends ProjectStatusUpdateInput {
  submit: boolean;
}

/** Same limits as the API (after trimming): `ProjectStatusUpdateFieldRules`. */
export const STATUS_UPDATE_TEXT_MAX = 4000;
export const STATUS_UPDATE_SHORT_TEXT_MAX = 200;
