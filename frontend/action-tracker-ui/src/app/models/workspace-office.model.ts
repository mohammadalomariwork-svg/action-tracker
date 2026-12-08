/**
 * Office settings of a workspace (WO-2026-12 F-6), on Workspace Settings:
 * `GET / PUT /api/workspaces/{id}/health-thresholds` and `GET / POST / DELETE /api/workspaces/{id}/office-staff`.
 * Shapes of `WorkspaceHealthThresholdsDto` / `WorkspaceOfficeStaffDto`.
 */

/** The workspace's own RAG thresholds (null = the system defaults), the system defaults and the pair in use. */
export interface WorkspaceHealthThresholds {
  workspaceId: string;
  /** Left out by the API (null) when the workspace has no pair of its own. */
  amberFromWorkingDays?: number | null;
  redAboveWorkingDays?: number | null;
  usesSystemDefaults: boolean;
  systemAmberFromWorkingDays: number;
  systemRedAboveWorkingDays: number;
  /** The pair this workspace's projects are coloured by. */
  effectiveAmberFromWorkingDays: number;
  effectiveRedAboveWorkingDays: number;
  /** The lowest and highest value a threshold may take (0 and 365). */
  minWorkingDays: number;
  maxWorkingDays: number;
}

/** `PUT …/health-thresholds`: both values, or neither ("use the system defaults"). */
export interface SetWorkspaceHealthThresholds {
  amberFromWorkingDays: number | null;
  redAboveWorkingDays: number | null;
}

/** One person on the office staff list. */
export interface WorkspaceOfficeStaff {
  userId: string;
  fullName: string;
  email?: string | null;
  isActive: boolean;
  /** Still an admin or member of the workspace. */
  isAdminOrMember: boolean;
  /** Their created action items count as office actions now (an admin or member of the workspace). */
  counts: boolean;
  addedAt: string;
  addedByName?: string | null;
}
