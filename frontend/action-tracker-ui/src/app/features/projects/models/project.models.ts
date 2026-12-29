import { ProjectRoleName } from '../../../models/project-people.model';

export enum ProjectType {
  Operational = 'operational',
  Strategic = 'strategic',
}

export enum ProjectStatus {
  Draft = 'draft',
  Active = 'active',
  OnHold = 'onHold',
  Completed = 'completed',
  Cancelled = 'cancelled',
  PendingApproval = 'pendingApproval',
}

export enum ProjectPriority {
  Low = 'low',
  Medium = 'medium',
  High = 'high',
  Critical = 'critical',
}

export interface SponsorInfo {
  userId: string;
  fullName: string;
  email: string;
}

export interface ProjectResponse {
  id: string;
  projectCode: string;
  name: string;
  description?: string;
  workspaceId: string;
  workspaceTitle: string;
  /** Global classification (Operational / Strategic) — shown as "Classification (global)". */
  projectType: ProjectType;
  /** Internal classification of the project's workspace (WO-2026-11 P-1), or null. */
  internalClassificationId?: string | null;
  internalClassificationName?: string | null;
  /** False when the project keeps a classification that has since been deactivated. */
  internalClassificationIsActive?: boolean | null;
  status: ProjectStatus;
  priority: ProjectPriority;
  strategicObjectiveId?: string;
  strategicObjectiveStatement?: string;
  /** WO-2026-15 ST-1: the strategy (plan) of the objective — left out when there is none or it is not shown. */
  strategicObjectivePlanId?: string | null;
  strategicObjectivePlanName?: string | null;
  /** The objective's strategy is archived: kept while unchanged, never newly chosen. Left out when there is no plan. */
  strategicObjectivePlanArchived?: boolean | null;
  projectManagerUserId: string;
  projectManagerName: string;
  sponsors: SponsorInfo[];
  /** WO-2026-12 F-6: the owning org unit (the project's department on the executive dashboards); left out when none. */
  ownerOrgUnitId?: string | null;
  /** Left out when the unit has been deleted since. */
  ownerOrgUnitName?: string | null;
  plannedStartDate: string;
  plannedEndDate: string;
  actualStartDate?: string;
  /** 2026-12-08: set when the project moved to Completed (or typed since); missing otherwise. */
  actualEndDate?: string | null;
  approvedBudget?: number;
  currency: string;
  isBaselined: boolean;
  isDeleted: boolean;
  /** WO-2026-11 P-4b: planned start when the project was approved (operational: submitted). */
  baselinePlannedStartDate?: string | null;
  /** P-4b: planned end at the baseline. */
  baselinePlannedEndDate?: string | null;
  /** P-4b: the project has a baseline — later changes of planned dates are recorded. */
  hasBaseline?: boolean;
  /** P-4b: planned start − baseline start, calendar days. */
  plannedStartBaselineVarianceDays?: number | null;
  /** P-4b: planned end − baseline end, calendar days (positive = late). */
  plannedEndBaselineVarianceDays?: number | null;
  actionItemCount: number;
  /**
   * WO-2026-15 PC-1: Completion — the share of the planned window that has passed, in working days of the
   * project's workspace calendar, 0–100 (one decimal). It measures time, not work: shown beside "Actions done"
   * (the project stats' `progress`). Worked out by the server only.
   */
  timeCompletion: number;
  /**
   * WO-2026-11 P-2: the caller's roles on this project — `leadProjectManager`,
   * `projectManager`, `sponsor`, `viewer`, `teamMember` (empty = none).
   */
  myRoles: ProjectRoleName[];
  /** The caller may change the project, its people, milestones and risks. */
  canManage: boolean;
  /** The caller sees the project's workspace itself (false = only through a project role). */
  canOpenWorkspace: boolean;
  /** WO-2026-16 SW-2b: false when its workspace is not in the caller's workspace list (left out otherwise): no link to it, and its own routes answer 404. */
  inWorkspaceList?: boolean | null;
  /**
   * WO-2026-11 P-2b (B5): the caller may press Submit for Approval — a PM of the
   * project or the Admin role. Whether the project is ready is `validate-submit`'s job.
   */
  canSubmit?: boolean;
  /**
   * WO-2026-11 P-2b (fix 1): the statuses a plain edit may set from the current one
   * (the current one included). Leaving Draft other than to Cancelled goes through
   * Submit for Approval.
   */
  allowedStatuses?: ProjectStatus[];
  /**
   * WO-2026-11 P-4 (AM-3): the caller may add, change and remove the project's
   * milestones and action items now — the manage right on a Draft, Active or On
   * Hold project. Add Milestone / Add Action Item / milestone Edit follow it.
   */
  canManageItems?: boolean;
  /** P-4: for a manager of a Pending Approval, Completed or Cancelled project, why milestones and items cannot change. */
  itemsLockedReason?: string | null;
  /**
   * P-4, per caller since P-4b (AM-6): this caller cannot change the planned dates of
   * the project or of its milestones — true unless they manage it and it is Draft,
   * Active or On Hold. Items carry their own flag.
   */
  plannedDatesFrozen?: boolean;
  /** WO-2026-12 F-2: when the last status update was submitted; missing when there is none. */
  lastStatusUpdateAt?: string | null;
  /** F-2: calendar days since the last submitted status update; missing when there is none. */
  daysSinceStatusUpdate?: number | null;
  /**
   * F-2 (Q6): an Active or On Hold project with no submitted status update for more than
   * `Portfolio:StaleAfterDays` (14) days — counted from the last update, else the actual
   * start, else the creation. Never true for other statuses.
   */
  isStale?: boolean;
  /** F-2 (Q8): the caller may press "Request status update" (sponsor, viewer or manager; Active / On Hold). */
  canRequestStatusUpdate?: boolean;
  createdAt: string;
  updatedAt?: string;
  projectTypeLabel: string;
  statusLabel: string;
  priorityLabel: string;
  /**
   * WO-2026-14 MM-5: the project's live meetings the caller sees — only on `GET /api/projects/{id}`
   * (missing on the lists and on the POST / PUT answers).
   */
  meetingCount?: number;
}

/**
 * WO-2026-11 P-4 (rule 6): `GET /projects/:id/date-conflicts` — existing records
 * whose planned dates do not nest. Read-only.
 */
export interface ProjectDateConflicts {
  projectId: string;
  projectPlannedStartDate: string;
  projectPlannedEndDate: string;
  plannedDatesFrozen: boolean;
  milestonesOutsideProject: MilestoneDateConflict[];
  itemsOutsideMilestone: ItemDateConflict[];
  /** Information, not a conflict: project items with no milestone. */
  itemsWithoutMilestone: ItemWithoutMilestone[];
  conflictCount: number;
}

export interface MilestoneDateConflict {
  milestoneId: string;
  milestoneCode: string;
  name: string;
  plannedStartDate: string;
  plannedDueDate: string;
  startsBeforeProject: boolean;
  endsAfterProject: boolean;
}

export interface ItemDateConflict {
  actionItemId: string;
  actionId: string;
  title: string;
  plannedStartDate?: string | null;
  plannedEndDate: string;
  milestoneId: string;
  milestoneCode: string;
  milestoneName: string;
  milestonePlannedStartDate: string;
  milestonePlannedDueDate: string;
  startBeforeMilestone: boolean;
  startAfterMilestone: boolean;
  endBeforeMilestone: boolean;
  endAfterMilestone: boolean;
}

export interface ItemWithoutMilestone {
  actionItemId: string;
  actionId: string;
  title: string;
  plannedStartDate?: string | null;
  plannedEndDate: string;
}

export interface ProjectCreate {
  name: string;
  description?: string;
  workspaceId: string;
  projectType: ProjectType;
  /** Optional internal classification: an active one of `workspaceId` (WO-2026-11 P-1). */
  internalClassificationId?: string;
  strategicObjectiveId?: string;
  /** WO-2026-12 F-6: optional owning org unit (a live one) — build with `ownerOrgUnitCreate`. */
  ownerOrgUnitId?: string;
  priority: ProjectPriority;
  projectManagerUserId: string;
  sponsorUserIds: string[];
  /** WO-2026-11 P-2: additional project managers (must be on the workspace's PM list). PUT: missing keeps. */
  additionalManagerUserIds?: string[];
  /** WO-2026-11 P-2: viewers (any active user). PUT: missing keeps. */
  viewerUserIds?: string[];
  /** WO-2026-11 P-2: team members (any active user). PUT: missing keeps. */
  teamMemberUserIds?: string[];
  plannedStartDate: string;
  plannedEndDate: string;
  approvedBudget?: number;
}

export interface ProjectUpdate {
  name: string;
  description?: string;
  projectType: ProjectType;
  /**
   * WO-2026-11 P-1 — build with `internalClassificationPatch`: an id sets it,
   * `clearInternalClassification` removes it, leaving both out keeps it.
   */
  internalClassificationId?: string;
  clearInternalClassification?: boolean;
  /**
   * WO-2026-12 F-6 — build with `ownerOrgUnitPatch`: an id sets the owning org unit (a live one),
   * `clearOwnerOrgUnit` removes it, leaving both out keeps it.
   */
  ownerOrgUnitId?: string;
  clearOwnerOrgUnit?: boolean;
  status: ProjectStatus;
  strategicObjectiveId?: string;
  priority: ProjectPriority;
  projectManagerUserId: string;
  sponsorUserIds: string[];
  /** WO-2026-11 P-2: additional project managers (must be on the workspace's PM list). PUT: missing keeps. */
  additionalManagerUserIds?: string[];
  /** WO-2026-11 P-2: viewers (any active user). PUT: missing keeps. */
  viewerUserIds?: string[];
  /** WO-2026-11 P-2: team members (any active user). PUT: missing keeps. */
  teamMemberUserIds?: string[];
  plannedStartDate: string;
  plannedEndDate: string;
  actualStartDate?: string;
  /**
   * 2026-12-08 — PUT: missing keeps the stored value; build it with `projectActualEndPatch`.
   * Only on a Completed project, not after today, not before the actual start.
   */
  actualEndDate?: string;
  approvedBudget?: number;
  /**
   * WO-2026-11 P-4b: reason kept with the schedule change when the planned dates of a
   * baselined project change. Required when the planned end moves later (D3).
   */
  scheduleChangeReason?: string;
}

export interface ProjectStats {
  milestoneCount: number;
  actionItemCount: number;
  /**
   * Share of the project's action items that are Done. Kept for older clients; the project page's Excel export
   * lists it as "Share of Items Done" (WO-2026-15 PC-1 step 2).
   */
  completionRate: number;
  /**
   * "Actions done" (WO-2026-15 PC-1 step 2, owner 2026-12-09): the dashboards' figure for the same project
   * (`ProjectRules.Progress` — Completed = 100; no action items = the mean of its milestones). Server only.
   */
  progress: number;
  onTimeRate: number;
  escalatedCount: number;
}

export interface ProjectFilter {
  workspaceId?: string;
  status?: ProjectStatus;
  projectType?: ProjectType;
  priority?: ProjectPriority;
  /** Only projects with this internal classification (WO-2026-11 P-1). */
  internalClassificationId?: string;
  /** Only projects without an internal classification. */
  unclassified?: boolean;
  searchTerm?: string;
  /** WO-2026-11 P-2: only projects where the caller holds a project role (My Projects). */
  mine?: boolean;
  pageNumber: number;
  pageSize: number;
  sortBy: string;
  sortDescending: boolean;
  includeDeleted?: boolean;
  /** When set, the API returns only projects linked to one of these objectives. */
  strategicObjectiveIds?: string[];
}

/**
 * `GET /projects/strategic-objectives-for-workspace/:id` — the objectives of the workspace's linked strategies that are
 * not archived, grouped by strategy in link order (WO-2026-15 ST-1).
 */
export interface StrategicObjectiveOption {
  id: string;
  statement: string;
  objectiveCode: string;
  /** WO-2026-15 ST-1: the objective's strategy, so a form can group the objectives of several strategies. */
  strategicPlanId: string;
  strategicPlanName: string;
}

export interface OrgUnitOption {
  id: string;
  name: string;
  code?: string;
}

/** WO-2026-11 P-4b (rule 6): `GET /projects/:id/schedule-changes`. */
export interface ProjectScheduleChanges {
  projectId: string;
  baselinePlannedStartDate?: string | null;
  baselinePlannedEndDate?: string | null;
  hasBaseline: boolean;
  /** Newest first. */
  changes: ProjectScheduleChange[];
}

export type ScheduleChangeRecordType = 'project' | 'milestone' | 'actionItem';
export type ScheduleChangeCause = 'direct' | 'approvedRequest' | 'followsProject' | 'widenedForItem';

export interface ProjectScheduleChange {
  id: string;
  recordType: ScheduleChangeRecordType;
  recordId: string;
  recordCode: string;
  recordName: string;
  /** The milestone / item is still live and visible (the list links to it). */
  recordAvailable: boolean;
  oldStartDate?: string | null;
  oldEndDate: string;
  newStartDate?: string | null;
  newEndDate: string;
  startShiftDays?: number | null;
  endShiftDays: number;
  changedByUserId?: string | null;
  changedByName?: string | null;
  changedAt: string;
  reason?: string | null;
  cause: ScheduleChangeCause;
  workflowRequestId?: string | null;
}
