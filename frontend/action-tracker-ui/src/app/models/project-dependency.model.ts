import { ProjectStatus } from '../features/projects/models/project.models';

/**
 * Cross-project dependencies (WO-2026-12 F-4) — `/api/projects/{id}/dependencies`. Display only:
 * a dependency never moves a date.
 *
 * A dependency says the **successor** (a project, or one of its milestones) needs the
 * **predecessor** (another project, or one of its milestones) to finish first. Inside one
 * project only a milestone → another milestone link exists. Whoever manages the successor's
 * project adds and removes it while that project is open (Draft, Active, On Hold); the
 * predecessor may be in any status.
 *
 * The API returns a dependency only when the caller sees **both** ends — a hidden end leaves no
 * trace, not even a count. The API leaves null properties out, so every optional value may be
 * missing. Every text is plain text — shown as text, never as markup.
 */
export const DEPENDENCY_NOTE_MAX = 500;

/** One end of a dependency, with the planned day that counts. */
export interface DependencyEnd {
  projectId: string;
  projectCode: string;
  projectName: string;
  projectStatus: ProjectStatus;
  /** Missing = the project itself (predecessor: its end; successor: its start). */
  milestoneId?: string | null;
  milestoneCode?: string | null;
  milestoneName?: string | null;
  milestoneIsGate?: boolean | null;
  milestoneIsKey?: boolean | null;
  /**
   * The planned day the dependency measures from or to (midnight UTC): a predecessor's milestone
   * due day or project end; a successor's milestone start or project start.
   */
  date: string;
}

export interface ProjectDependency {
  id: string;
  predecessor: DependencyEnd;
  successor: DependencyEnd;
  note?: string | null;
  /**
   * Working days (the successor's workspace calendar) between the predecessor finishing and the
   * successor starting; negative = a conflict.
   */
  slackWorkingDays: number;
  /** The successor is planned to start on or before the day the predecessor finishes. */
  isConflict: boolean;
  createdByUserId: string;
  createdByName: string;
  createdAt: string;
  /** May delete it now: manages the successor's project, and that project is open. */
  canDelete: boolean;
}

export interface ProjectDependencyList {
  projectId: string;
  /** What this project (or one of its milestones) needs from another project. */
  needs: ProjectDependency[];
  /** Other projects that need this project (or one of its milestones). */
  neededBy: ProjectDependency[];
  /** Between two milestones of this project — the project Gantt draws them as arrows. */
  inside: ProjectDependency[];
  /** May add a dependency now (manages the project and it is open). The route also needs Projects.Edit. */
  canAdd: boolean;
  /** For a manager of a closed project: why dependencies cannot be added or removed. */
  closedReason?: string | null;
}

/** Body of `POST /api/projects/{id}/dependencies` — the route's project is the successor. */
export interface CreateProjectDependency {
  predecessorProjectId: string;
  /** Missing = the predecessor project's end. */
  predecessorMilestoneId?: string | null;
  /** Missing = this project's start. */
  successorMilestoneId?: string | null;
  note?: string | null;
}

export interface DependencyCandidateMilestone {
  id: string;
  code: string;
  name: string;
  plannedStartDate: string;
  plannedDueDate: string;
  isGate: boolean;
  isKeyMilestone: boolean;
}

/** A project the Add form offers, with its milestones (never the General milestone). */
export interface DependencyCandidate {
  projectId: string;
  projectCode: string;
  projectName: string;
  status: ProjectStatus;
  plannedStartDate: string;
  plannedEndDate: string;
  /** The project the form is for: only its milestones can be linked to each other. */
  isThisProject: boolean;
  milestones: DependencyCandidateMilestone[];
}

export interface DependencyCandidateList {
  items: DependencyCandidate[];
  /** More projects match than were returned — type more of the code or name. */
  hasMore: boolean;
}
