import { ActionPriority, ActionStatus } from '../../core/models/action-item.model';
import { API_ACTION_ITEMS, API_MANAGEMENT_DASHBOARD, API_RECENT_ACTIVITY } from '../testing/api-fixtures';
import { actionStatusLabel, toActionPriority, toActionStatus, withCurrentStatus } from './action-enum.util';

describe('toActionStatus / toActionPriority — the values the API sends', () => {
  const statuses = [ActionStatus.ToDo, ActionStatus.InProgress, ActionStatus.InReview, ActionStatus.Done,
    ActionStatus.Overdue, ActionStatus.Deferred, ActionStatus.Cancelled];

  it('reads an action item response: the camelCase string and its code', () => {
    API_ACTION_ITEMS.forEach((item, i) => {
      expect(typeof item['status']).toBe('string');
      expect(toActionStatus(item['status'], item['statusCode'])).toBe(statuses[i]);
      expect(toActionStatus(item['status'])).withContext('string alone').toBe(statuses[i]);
      expect(toActionStatus(undefined, item['statusCode'])).withContext('code alone').toBe(statuses[i]);
      expect(toActionPriority(item['priority'], item['priorityCode'])).toBe(item['priorityCode'] as ActionPriority);
      expect(toActionPriority(item['priority'])).withContext('string alone').toBe(item['priorityCode'] as ActionPriority);
    });
  });

  it('reads /management: recent activity sends the PascalCase name, critical actions the item response', () => {
    API_RECENT_ACTIVITY.forEach((a, i) => expect(toActionStatus(a['status'])).toBe(statuses[i]));
    expect(API_RECENT_ACTIVITY.map(a => a['status'])).toEqual(['ToDo', 'InProgress', 'InReview', 'Done', 'Overdue', 'Deferred', 'Cancelled']);
    const critical = API_MANAGEMENT_DASHBOARD['criticalActions'] as Record<string, unknown>[];
    expect(critical.length).toBeGreaterThan(0);
    critical.forEach(c => {
      expect(toActionStatus(c['status'], c['statusCode'])).toBe(c['statusCode'] as ActionStatus);
      expect(toActionPriority(c['priority'], c['priorityCode'])).toBe(c['priorityCode'] as ActionPriority);
    });
  });

  it('still reads the numeric enum, a numeric string and a label', () => {
    expect(toActionStatus(ActionStatus.Deferred)).toBe(ActionStatus.Deferred);
    expect(toActionStatus('6')).toBe(ActionStatus.Deferred);
    expect(toActionStatus('In Progress')).toBe(ActionStatus.InProgress);
    expect(toActionStatus('to_do')).toBe(ActionStatus.ToDo);
    expect(toActionPriority(ActionPriority.Critical)).toBe(ActionPriority.Critical);
    expect(toActionPriority('CRITICAL')).toBe(ActionPriority.Critical);
  });

  it('the code wins over the string; an unknown code falls back to the string', () => {
    expect(toActionStatus('done', ActionStatus.Cancelled)).toBe(ActionStatus.Cancelled);
    expect(toActionStatus('done', 99)).toBe(ActionStatus.Done);
    expect(toActionPriority('low', null)).toBe(ActionPriority.Low);
  });

  it('gives null for anything else', () => {
    for (const v of [undefined, null, '', '  ', 'archived', 0, 8, 99, '0', 1.5, {}, [], true]) {
      expect(toActionStatus(v)).withContext(JSON.stringify(v)).toBeNull();
    }
    expect(toActionPriority('urgent')).toBeNull();
    expect(toActionPriority(5)).toBeNull();
  });

  it('names a status that arrives without a label, and shows an unknown one as it is', () => {
    expect(API_RECENT_ACTIVITY.map(a => actionStatusLabel(a['status'] as string)))
      .toEqual(API_ACTION_ITEMS.map(i => i['statusLabel'] as string));
    expect(actionStatusLabel('Archived')).toBe('Archived');
    expect(actionStatusLabel(null)).toBe('');
  });

  it('an edit form offers the item\'s own status when its list does not have it', () => {
    const options = [{ value: ActionStatus.ToDo, label: 'To Do' }];
    expect(withCurrentStatus(options, ActionStatus.ToDo)).toBe(options);
    expect(withCurrentStatus(options, undefined)).withContext('a new item').toBe(options);
    expect(withCurrentStatus(options, ActionStatus.Deferred)).toEqual([...options, { value: ActionStatus.Deferred, label: 'Deferred' }]);
  });
});
