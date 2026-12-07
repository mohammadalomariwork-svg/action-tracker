export enum ProjectPhase {
  Initiation = 1,
  Planning = 2,
  Execution = 3,
  MonitoringAndControlling = 4,
  Closing = 5,
}

export const ProjectPhaseLabels: Record<ProjectPhase, string> = {
  [ProjectPhase.Initiation]: 'Initiation',
  [ProjectPhase.Planning]: 'Planning',
  [ProjectPhase.Execution]: 'Execution',
  [ProjectPhase.MonitoringAndControlling]: 'Monitoring & Controlling',
  [ProjectPhase.Closing]: 'Closing',
};

/** Maps camelCase API strings to numeric enum values */
export const ProjectPhaseFromApi: Record<string, ProjectPhase> = {
  initiation: ProjectPhase.Initiation,
  planning: ProjectPhase.Planning,
  execution: ProjectPhase.Execution,
  monitoringAndControlling: ProjectPhase.MonitoringAndControlling,
  closing: ProjectPhase.Closing,
};

/** WO-2026-11 P-4 (AM-1): shown wherever a milestone has no phase. */
export const NO_PHASE_LABEL = 'No phase';

/**
 * The phase a milestone has, as the numeric enum, or null for no phase (P-4).
 * The API sends a camelCase string, leaves the property out for no phase, and
 * a number is accepted as it is. Never falls back to Initiation.
 */
export function toProjectPhase(value: unknown): ProjectPhase | null {
  if (value === null || value === undefined || value === '') return null;
  if (typeof value === 'number') return value in ProjectPhaseLabels ? value as ProjectPhase : null;
  return ProjectPhaseFromApi[String(value)] ?? null;
}

/** The phase's label, or "No phase". */
export function projectPhaseLabel(value: unknown): string {
  const phase = toProjectPhase(value);
  return phase === null ? NO_PHASE_LABEL : ProjectPhaseLabels[phase];
}

export enum MilestoneStatus {
  NotStarted = 1,
  InProgress = 2,
  Completed = 3,
  Delayed = 4,
  Cancelled = 5,
}

export const MilestoneStatusLabels: Record<MilestoneStatus, string> = {
  [MilestoneStatus.NotStarted]: 'Not Started',
  [MilestoneStatus.InProgress]: 'In Progress',
  [MilestoneStatus.Completed]: 'Completed',
  [MilestoneStatus.Delayed]: 'Delayed',
  [MilestoneStatus.Cancelled]: 'Cancelled',
};

/** How the API writes a milestone's status (there is no numeric code beside it). */
export type MilestoneStatusName = 'notStarted' | 'inProgress' | 'completed' | 'delayed' | 'cancelled';

/** The numeric enum behind each API name: read `MilestoneResponse.status` through this. */
export const MilestoneStatusFromApi: Record<MilestoneStatusName, MilestoneStatus> = {
  notStarted: MilestoneStatus.NotStarted,
  inProgress: MilestoneStatus.InProgress,
  completed: MilestoneStatus.Completed,
  delayed: MilestoneStatus.Delayed,
  cancelled: MilestoneStatus.Cancelled,
};

export interface MilestoneResponse {
  id: string;
  milestoneCode: string;
  name: string;
  description?: string;
  projectId: string;
  sequenceOrder: number;
  plannedStartDate: string;
  plannedDueDate: string;
  actualCompletionDate?: string;
  isDeadlineFixed: boolean;
  /** Optional (WO-2026-11 P-4): absent = no phase. Arrives as a camelCase string — read it with `toProjectPhase`. */
  phase?: ProjectPhase | string | null;
  /** The phase's name, or "No phase". */
  phaseLabel: string;
  /** P-4 (AM-2): the project's General milestone, where items added without a milestone go. */
  isGeneral?: boolean;
  /** WO-2026-12 F-1: a gate — a diamond on the Gantt. Never the General milestone. */
  isGate: boolean;
  /** WO-2026-12 F-1: a key milestone. Never the General milestone. */
  isKeyMilestone: boolean;
  /** P-4: the caller may delete it — they may change the project's milestones now and it holds no action item. */
  canDelete?: boolean;
  status: MilestoneStatusName;
  completionPercentage: number;
  approverUserId?: string;
  approverName?: string;
  baselinePlannedStartDate?: string;
  baselinePlannedDueDate?: string;
  scheduleVarianceDays?: number;
  /** WO-2026-11 P-4b: added after the project's baseline ("added after approval") — no variance. */
  addedAfterBaseline?: boolean;
  /** P-4b: planned start − baseline start, calendar days. */
  plannedStartBaselineVarianceDays?: number | null;
  /** P-4b: planned due − baseline due, calendar days (positive = late). */
  plannedEndBaselineVarianceDays?: number | null;
  /** P-4b: actual completion − baseline due, calendar days; null without an actual completion. */
  actualEndBaselineVarianceDays?: number | null;
  createdAt: string;
  updatedAt?: string;
  statusLabel: string;
}

export interface MilestoneCreate {
  name: string;
  description?: string;
  sequenceOrder: number;
  /** Optional (WO-2026-11 P-4): null = no phase. */
  phase: ProjectPhase | null;
  plannedStartDate: string;
  plannedDueDate: string;
  isDeadlineFixed: boolean;
  completionPercentage: number;
  approverUserId?: string;
  /** WO-2026-12 F-1: missing = false. */
  isGate?: boolean;
  /** WO-2026-12 F-1: missing = false. */
  isKeyMilestone?: boolean;
}

export interface MilestoneStats {
  totalActionItems: number;
  completionRate: number;
  onTimeDeliveryRate: number;
  escalatedActionItems: number;
}

export interface MilestoneUpdate {
  name: string;
  description?: string;
  sequenceOrder: number;
  /** Optional (WO-2026-11 P-4): null = no phase. */
  phase: ProjectPhase | null;
  plannedStartDate: string;
  plannedDueDate: string;
  actualCompletionDate?: string;
  isDeadlineFixed: boolean;
  status: MilestoneStatus;
  completionPercentage: number;
  approverUserId?: string;
  /** WO-2026-11 P-4b: optional reason kept with the schedule change after the project's baseline. */
  scheduleChangeReason?: string;
  /** WO-2026-11 P-3 (item 7): move the milestone's action items (and sub-items) with it — both dates moved by the same working days. */
  moveActionItems?: boolean;
  /** WO-2026-12 F-1: missing = keep the stored flag; true is refused on the General milestone. */
  isGate?: boolean;
  /** WO-2026-12 F-1: missing = keep the stored flag; true is refused on the General milestone. */
  isKeyMilestone?: boolean;
}

/** WO-2026-12 F-1: the server's refusal when the General milestone is flagged (`MilestoneFlagRules`). */
export const GENERAL_MILESTONE_FLAGS_MESSAGE = 'The General milestone cannot be a gate or a key milestone.';
