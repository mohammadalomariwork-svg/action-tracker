/**
 * Project decisions (WO-2026-12 F-3) — `/api/projects/{id}/decisions` and `/api/decisions/mine`.
 *
 * A decision is raised by someone who manages the project (`canRaise`), for a decision owner who
 * already sees the project. It is Pending until the owner, a sponsor of the project or an Admin
 * decides it (`canDecide`, text required), or a manager withdraws it (`canWithdraw`). Decided and
 * withdrawn decisions are read-only for every role (the API answers 409). Raise, edit, delete and
 * restore need an open project (Draft, Active, On Hold — `closedReason` says why not); decide and
 * withdraw work in every project status.
 *
 * The API leaves null properties out, so every optional value may be missing. Every text is plain
 * text — shown as text, never as markup.
 */
export type ProjectDecisionStatus = 'pending' | 'decided' | 'withdrawn';

export const DECISION_TITLE_MAX = 255;
export const DECISION_TEXT_MAX = 4000;
export const DECISION_IMPACT_MAX = 500;

export interface ProjectDecision {
  id: string;
  projectId: string;
  projectCode: string;
  projectName: string;
  /** DEC-NNN, per project. */
  decisionCode: string;
  title: string;
  description?: string | null;
  impactIfLate?: string | null;
  /** Optional; a calendar day (UTC midnight). */
  neededByDate?: string | null;
  milestoneId?: string | null;
  /** Missing when the milestone was deleted since. */
  milestoneCode?: string | null;
  milestoneName?: string | null;
  decisionOwnerUserId: string;
  decisionOwnerName: string;
  status: ProjectDecisionStatus;
  raisedByUserId: string;
  raisedByName: string;
  raisedAt: string;
  decisionText?: string | null;
  decidedByUserId?: string | null;
  decidedByName?: string | null;
  decidedAt?: string | null;
  withdrawnByUserId?: string | null;
  withdrawnByName?: string | null;
  withdrawnAt?: string | null;
  createdAt: string;
  updatedAt?: string | null;
  isDeleted: boolean;
  /** Whole days since it was raised, while pending. */
  daysPending?: number | null;
  /** Pending for more than `oldAfterDays` days. */
  isOld: boolean;
  /** Pending with a needed-by date before today. */
  isOverdue: boolean;
  /** May edit and delete it (manages the project, pending, project open). */
  canManage: boolean;
  /** May withdraw it (manages the project, pending; any project status). */
  canWithdraw: boolean;
  /** May decide it (owner, sponsor or Admin; pending; any project status). */
  canDecide: boolean;
  /** On a deleted decision: may restore it (manages the project, project open). */
  canRestore: boolean;
  /** Files attached to it (2026-12-08): added by whoever may edit it (`canManage`), read-only once decided or withdrawn. */
  documentCount: number;
}

export interface ProjectDecisionList {
  projectId: string;
  /** Pending first (needed-by date, then raised), then decided and withdrawn, newest first. */
  items: ProjectDecision[];
  /** May raise a decision now (manages the project and it is open). The route also needs Projects.Edit. */
  canRaise: boolean;
  /** For a caller who manages the project while it is closed: why raise / edit / delete / restore are refused. */
  closedReason?: string | null;
  oldAfterDays: number;
}

/** Counts of the project's live decisions — the same rules as the list's rows. */
export interface ProjectDecisionStats {
  projectId: string;
  total: number;
  pending: number;
  decided: number;
  withdrawn: number;
  oldPending: number;
  overduePending: number;
  oldAfterDays: number;
}

/** Someone who may be chosen as decision owner: they already see the project. */
export interface DecisionOwnerOption {
  userId: string;
  fullName: string;
  email?: string | null;
  /** How they see the project: Lead project manager, Project manager, Sponsor, Viewer, Team member, Workspace admin, Workspace member. */
  links: string[];
}

/** Raise or edit (an edit replaces every field; a missing optional value is cleared). */
export interface ProjectDecisionInput {
  title: string;
  description: string | null;
  impactIfLate: string | null;
  /** `yyyy-MM-dd` or null. */
  neededByDate: string | null;
  milestoneId: string | null;
  decisionOwnerUserId: string;
}
