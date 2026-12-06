import { ActionItem } from '../../core/models/action-item.model';

/** How an action item's planned end is marked on a list: late (red), soon (amber) or not at all. */
export type ActionDueTone = 'late' | 'soon' | null;

type DueFacts = Pick<ActionItem, 'isOpen' | 'isOverdue' | 'daysUntilDue'>;

/**
 * The one rule for marking an action item's planned end (My Actions, the action, workspace and
 * milestone pages, Recent Items, the drill-down drawer). It reads the API's flags, which are the
 * dashboards' rules (ActionItemRules in DashboardRules.cs) — there is no client copy of them:
 * - only an open item is marked (`isOpen`) — never a Done, Deferred or Cancelled one; without the flag
 *   (an API older than this rule) nothing is marked, so deploy the API first;
 * - late: `isOverdue` (flagged Overdue or past its planned end; not on its due day);
 * - soon: planned end within 3 days (`daysUntilDue` ≤ 3).
 */
export function actionDueTone(item: DueFacts): ActionDueTone {
  if (!item.isOpen) return null;
  if (item.isOverdue) return 'late';
  if (item.daysUntilDue != null && item.daysUntilDue <= 3) return 'soon';
  return null;
}

/** The Bootstrap classes the pages put on the date. */
export function actionDueDateClass(item: DueFacts): string {
  switch (actionDueTone(item)) {
    case 'late': return 'text-danger fw-semibold';
    case 'soon': return 'text-warning fw-semibold';
    default:     return '';
  }
}

/**
 * The words of a short note beside the planned end, or '' for an item that is not open.
 * A late item says how many days it is past its planned end, or just "Overdue" when it is
 * flagged Overdue before that day; the others say how far the planned end is (`soon(days)`).
 */
export function actionDueNote(item: DueFacts, soon: (days: number) => string): string {
  if (!item.isOpen) return '';
  if (item.isOverdue) return item.daysUntilDue < 0 ? `${-item.daysUntilDue}d overdue` : 'Overdue';
  return soon(item.daysUntilDue);
}
