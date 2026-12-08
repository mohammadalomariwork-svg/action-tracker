import { CreateProjectDependency, DEPENDENCY_NOTE_MAX, DependencyEnd } from '../../models/project-dependency.model';
import { ProjectStatus } from '../../features/projects/models/project.models';

/**
 * Client copy of the value rules of project dependencies (WO-2026-12 F-4) — server
 * `ProjectDependencyRules` (`EnsureNote`, `IsSelfLink`, the "choose the project" check of
 * `ProjectDependencyService.CreateAsync`). **Change both together.** The messages are the
 * server's, word for word; the server still decides (and alone checks loops, duplicates,
 * visibility and the open-project rule).
 */
export const DEPENDENCY_NOTE_TOO_LONG = 'Note must be 500 characters or fewer.';
export const DEPENDENCY_PREDECESSOR_REQUIRED = 'Choose the project this one needs.';
export const DEPENDENCY_SELF_LINK =
  'A dependency joins two different things. Inside one project, link one milestone to another milestone.';

/** A project's status in words (the dependency rows name the other project's status when it is not Active). */
export const PROJECT_STATUS_WORDS: Readonly<Record<ProjectStatus, string>> = {
  [ProjectStatus.Draft]: 'Draft',
  [ProjectStatus.Active]: 'Active',
  [ProjectStatus.OnHold]: 'On Hold',
  [ProjectStatus.Completed]: 'Completed',
  [ProjectStatus.Cancelled]: 'Cancelled',
  [ProjectStatus.PendingApproval]: 'Pending Approval',
};

/** The Add form; '' = not chosen (a milestone: the project itself). */
export interface DependencyFormValues {
  /** The project this one needs (may be this project, for a milestone → milestone link). */
  predecessorProjectId: string;
  predecessorMilestoneId: string;
  successorMilestoneId: string;
  note: string;
}

export const EMPTY_DEPENDENCY_FORM: DependencyFormValues = {
  predecessorProjectId: '',
  predecessorMilestoneId: '',
  successorMilestoneId: '',
  note: '',
};

/**
 * Inside one project a dependency links one milestone to another: a project to itself, a project
 * to one of its own milestones (either way) and a milestone to itself are refused (server
 * `ProjectDependencyRules.IsSelfLink`).
 */
export function isSelfLink(
  predecessor: { projectId: string; milestoneId: string | null },
  successor: { projectId: string; milestoneId: string | null },
): boolean {
  return predecessor.projectId === successor.projectId
    && (!predecessor.milestoneId || !successor.milestoneId || predecessor.milestoneId === successor.milestoneId);
}

/** What the server would refuse in the form's values (400), in the server's words. */
export function dependencyProblems(form: DependencyFormValues, thisProjectId: string): string[] {
  const problems: string[] = [];
  if (!form.predecessorProjectId) {
    problems.push(DEPENDENCY_PREDECESSOR_REQUIRED);
  } else if (isSelfLink(
    { projectId: form.predecessorProjectId, milestoneId: form.predecessorMilestoneId || null },
    { projectId: thisProjectId, milestoneId: form.successorMilestoneId || null },
  )) {
    problems.push(DEPENDENCY_SELF_LINK);
  }
  if (form.note.trim().length > DEPENDENCY_NOTE_MAX) problems.push(DEPENDENCY_NOTE_TOO_LONG);
  return problems;
}

/** The POST body: empty choices left out, the note trimmed (missing when empty). */
export function toDependencyInput(form: DependencyFormValues): CreateProjectDependency {
  const body: CreateProjectDependency = { predecessorProjectId: form.predecessorProjectId };
  if (form.predecessorMilestoneId) body.predecessorMilestoneId = form.predecessorMilestoneId;
  if (form.successorMilestoneId) body.successorMilestoneId = form.successorMilestoneId;
  const note = form.note.trim();
  if (note) body.note = note;
  return body;
}

/**
 * The slack in words. The server works it out (`DependencyRules.SlackWorkingDays`, the
 * successor's workspace calendar): working days strictly between the predecessor finishing and
 * the successor starting; negative = the successor starts on or before the day the predecessor
 * finishes (the number of working days they overlap, at least 1).
 */
export function slackLabel(slackWorkingDays: number, isConflict: boolean): string {
  if (isConflict || slackWorkingDays < 0) {
    const n = Math.max(1, Math.abs(slackWorkingDays));
    return `Conflict: overlaps by ${n} working day${n === 1 ? '' : 's'}`;
  }
  if (slackWorkingDays === 0) return 'No slack';
  return `${slackWorkingDays} working day${slackWorkingDays === 1 ? '' : 's'} of slack`;
}

/** "PRJ-2026-047 Vendor framework" or, for a milestone end, "MS-010 Vendor contract signed". */
export function endName(end: DependencyEnd): string {
  return end.milestoneId
    ? `${end.milestoneCode ?? ''} ${end.milestoneName ?? ''}`.trim()
    : `${end.projectCode} ${end.projectName}`.trim();
}
