import {
  DECISION_IMPACT_MAX, DECISION_TEXT_MAX, DECISION_TITLE_MAX, ProjectDecisionInput, ProjectDecisionStatus,
} from '../../models/project-decision.model';

/**
 * WO-2026-12 F-3 — client copy of the server's `ProjectDecisionFieldRules`
 * (`Features/ProjectDecisions/ProjectDecisionRules.cs`): after trimming, a title is required and
 * at most 255 characters, the description at most 4,000, the impact if late at most 500, a
 * decision owner is required; deciding needs a decision text of at most 4,000. Same wording and
 * order as the server. **Change both together.** The server checks every save regardless.
 */
export const DECISION_TITLE_REQUIRED = 'Title is required.';
export const DECISION_OWNER_REQUIRED = 'Choose the decision owner.';
export const DECISION_TEXT_REQUIRED = 'Write the decision.';

/** The form's values as typed (needed-by `yyyy-MM-dd` or empty, milestone id or empty). */
export interface DecisionFormValues {
  title: string;
  description: string;
  impactIfLate: string;
  neededByDate: string;
  milestoneId: string;
  decisionOwnerUserId: string;
}

export const EMPTY_DECISION_FORM: DecisionFormValues = {
  title: '', description: '', impactIfLate: '', neededByDate: '', milestoneId: '', decisionOwnerUserId: '',
};

/** The server's `TooLongMessage` (`{max:N0}` → "4,000"). */
export function decisionTooLongMessage(field: string, max: number): string {
  return `${field} must not exceed ${max.toLocaleString('en-US')} characters.`;
}

function trimmedLength(value: string | null | undefined): number {
  return (value ?? '').trim().length;
}

/** Every problem of a raise / edit, in the server's order. Empty = may be saved. */
export function decisionProblems(v: DecisionFormValues): string[] {
  const problems: string[] = [];
  if (trimmedLength(v.title) === 0) problems.push(DECISION_TITLE_REQUIRED);
  else if (trimmedLength(v.title) > DECISION_TITLE_MAX) problems.push(decisionTooLongMessage('Title', DECISION_TITLE_MAX));
  if (trimmedLength(v.description) > DECISION_TEXT_MAX) problems.push(decisionTooLongMessage('Description', DECISION_TEXT_MAX));
  if (trimmedLength(v.impactIfLate) > DECISION_IMPACT_MAX) problems.push(decisionTooLongMessage('Impact if late', DECISION_IMPACT_MAX));
  if (trimmedLength(v.decisionOwnerUserId) === 0) problems.push(DECISION_OWNER_REQUIRED);
  return problems;
}

/** The problem of a decide, or null. */
export function decideProblem(text: string | null | undefined): string | null {
  if (trimmedLength(text) === 0) return DECISION_TEXT_REQUIRED;
  if (trimmedLength(text) > DECISION_TEXT_MAX) return decisionTooLongMessage('Decision', DECISION_TEXT_MAX);
  return null;
}

/** The body sent to the API: trimmed texts, empty ones as null. */
export function toDecisionInput(v: DecisionFormValues): ProjectDecisionInput {
  const t = (s: string) => (s ?? '').trim() || null;
  return {
    title: (v.title ?? '').trim(),
    description: t(v.description),
    impactIfLate: t(v.impactIfLate),
    neededByDate: t(v.neededByDate),
    milestoneId: t(v.milestoneId),
    decisionOwnerUserId: (v.decisionOwnerUserId ?? '').trim(),
  };
}

export const DECISION_STATUS_LABELS: Record<ProjectDecisionStatus, string> = {
  pending: 'Pending',
  decided: 'Decided',
  withdrawn: 'Withdrawn',
};

/** "today" / "1 day" / "N days" for the server's `daysPending`. */
export function daysPendingLabel(days: number | null | undefined): string | null {
  if (days == null || days < 0) return null;
  if (days === 0) return 'raised today';
  return days === 1 ? '1 day' : `${days} days`;
}
