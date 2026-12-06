import { ActionItem } from '../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../testing/api-fixtures';
import { actionDueDateClass, actionDueNote, actionDueTone } from './action-due.util';

// The fixtures are the API's JSON (one item per status). `isOpen` / `isOverdue` are the API's
// flags — the dashboards' rules, computed by the server (OverdueRuleTests pins them there).
// Each case below sets them as the API sends them for that status and planned end.
const ITEMS = API_ACTION_ITEMS as unknown as ActionItem[];
const [toDo, inProgress, , done, overdue, deferred, cancelled] = ITEMS;
const at = (item: ActionItem, daysUntilDue: number, isOverdue = false): ActionItem => ({ ...item, daysUntilDue, isOverdue });
const words = (days: number) => `in ${days}d`;

describe('action-due.util — how a planned end is marked', () => {
  it('marks only open items: never a Done, Deferred or Cancelled one, past its planned end or close to it', () => {
    for (const item of [done, deferred, cancelled]) {
      expect(item.isOpen).withContext(item.title).toBeFalse();
      for (const days of [-30, -1, 0, 1, 3, 10]) {
        expect(actionDueTone(at(item, days))).withContext(`${item.title} ${days}d`).toBeNull();
        expect(actionDueDateClass(at(item, days))).toBe('');
        expect(actionDueNote(at(item, days), words)).withContext(`${item.title} ${days}d`).toBe('');
      }
    }
  });

  it('keys on the API\'s isOpen, not on the status: a closed item stays unmarked even if flagged overdue', () => {
    expect(actionDueTone(at(deferred, -5, true))).toBeNull();
    expect(actionDueTone({ ...at(toDo, 1), isOpen: false })).toBeNull();
    expect(actionDueTone({ ...at(deferred, 1), isOpen: true })).toBe('soon');
  });

  it('marks an open item late when the API flags it overdue, soon within 3 days, and not otherwise', () => {
    expect(actionDueDateClass(at(toDo, -1, true))).toBe('text-danger fw-semibold');
    expect(actionDueDateClass(at(inProgress, 0))).withContext('due day: not overdue').toBe('text-warning fw-semibold');
    expect(actionDueDateClass(at(toDo, 3))).toBe('text-warning fw-semibold');
    expect(actionDueDateClass(at(toDo, 4))).toBe('');
  });

  it('marks an item flagged Overdue late before its planned end (the API flags it)', () => {
    expect(overdue.isOverdue).toBeTrue();
    expect(overdue.daysUntilDue).toBeGreaterThan(0);
    expect(actionDueTone(overdue)).toBe('late');
  });

  it('notes how late an open item is, "Overdue" for one flagged before its planned end, else the caller\'s words', () => {
    expect(actionDueNote(at(toDo, -5, true), words)).toBe('5d overdue');
    expect(actionDueNote(overdue, words)).toBe('Overdue');
    expect(actionDueNote(at(inProgress, 0), words)).toBe('in 0d');
    expect(actionDueNote(at(toDo, 12), words)).toBe('in 12d');
  });
});
