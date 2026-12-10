import { WidgetKey } from '../../../models/dashboard-widget.model';
import { EMPTY_GROUPS, NO_LINKED_STRATEGY, emptyGroupMessage, emptyGroups, isWidgetEmpty, strategyEmptyText } from './widget-empty';
import { db2 } from '../../../shared/testing/db2-fixtures';
import { WIDGET_REGISTRY } from './widget-registry';
import { NO_RECORDS as NONE, WIDGET_DATA } from './testing/widget-test-data';

// WO-2026-11 D-3: when there is nothing to report on, a dashboard says so once.
const PAGES: Record<string, WidgetKey[]> = {
  actions:  ['actions.stats', 'actions.status', 'actions.created-vs-completed', 'actions.by-priority', 'actions.by-due', 'actions.by-age', 'staff.workload', 'actions.by-workspace'],
  projects: ['projects.stats', 'projects.health', 'projects.status', 'projects.type-split', 'projects.progress-bands', 'projects.health-by-workspace', 'projects.attention', 'projects.milestones'],
  strategy: ['strategy.stats', 'strategy.kpi-health', 'strategy.objectives-ranked', 'strategy.kpis-weakest', 'strategy.projects', 'strategy.plans'],
};
const board = (keys: WidgetKey[]) => keys.map(k => ({ id: k, widgetKey: k }));

describe('Empty dashboards', () => {
  it('a standard dashboard without records: its panels give way to one message, the figures stay', () => {
    for (const [group, keys] of Object.entries(PAGES)) {
      const replaced = emptyGroups(board(keys), id => NONE[id]);
      expect([...replaced.keys()]).withContext(group).toEqual(keys.slice(1));
      expect(new Set(replaced.values())).withContext(group).toEqual(new Set([group as 'actions']));
    }
  });

  it('with records every panel is drawn', () => {
    for (const keys of Object.values(PAGES)) expect(emptyGroups(board(keys), id => WIDGET_DATA[id]).size).toBe(0);
  });

  it('records, but none open or under way: no message for the whole group', () => {
    const data: Record<string, unknown> = { ...NONE, 'actions.stats': { total: 4 }, 'actions.status': { total: 4, byStatus: [] } };
    expect(emptyGroups(board(PAGES['actions']), id => data[id]).size).toBe(0);
    // Open items only on this dashboard: nothing says there are no records at all.
    expect(emptyGroups(board(['actions.by-priority', 'actions.by-due']), id => NONE[id]).size).toBe(0);
  });

  it('a panel that has something keeps the group: a widget may be limited to other workspaces', () => {
    const data: Record<string, unknown> = { ...NONE, 'actions.by-workspace': WIDGET_DATA['actions.by-workspace'] };
    expect(emptyGroups(board(PAGES['actions']), id => data[id]).size).toBe(0);
  });

  it('nothing is said while loading or after a failure', () => {
    expect(emptyGroups(board(PAGES['projects']), () => null).size).toBe(0);
  });

  it('the Overview\'s panels always speak for themselves', () => {
    const keys: WidgetKey[] = ['actions.summary', 'actions.my-actions', 'staff.team-activity', 'actions.recent'];
    expect(emptyGroups(board(keys), id => NONE[id] ?? { total: 0, items: [] }).size).toBe(0);
  });

  it('a widget with sample data is never empty', () => {
    for (const key of WIDGET_REGISTRY.keys()) expect(isWidgetEmpty(key, WIDGET_DATA[key])).withContext(key).toBeFalse();
  });
});

// WO-2026-15 DB-2 (Q11): workspaces without a strategy are said so — once for the group, in each panel otherwise.
describe('No strategy linked to the selected workspaces', () => {
  const NONE_LINKED = db2().noneByKey;
  const keys = PAGES['strategy'];

  it('the whole strategy group, its stat row too, gives way to the Q11 sentence (no "Go to Strategy")', () => {
    const replaced = emptyGroups(board(keys), id => NONE_LINKED[id as WidgetKey]);
    expect([...replaced.keys()].sort()).toEqual([...keys].sort());
    const message = emptyGroupMessage('strategy', board(keys), id => NONE_LINKED[id as WidgetKey]);
    expect(message.text).toBe(NO_LINKED_STRATEGY);
    expect(message.link).toBeUndefined();
  });

  it('any one strategy widget alone gives way too, the stat row included', () => {
    for (const key of keys) {
      expect([...emptyGroups(board([key]), id => NONE_LINKED[id as WidgetKey]).keys()]).withContext(key).toEqual([key]);
    }
  });

  it('nothing in scope on an unlinked dashboard: the usual message, the stat row keeps its zeros', () => {
    expect([...emptyGroups(board(keys), id => NONE[id]).keys()]).toEqual(keys.slice(1));
    expect(emptyGroupMessage('strategy', board(keys), id => NONE[id])).toBe(EMPTY_GROUPS.strategy);
    expect(emptyGroupMessage('actions', board(PAGES['actions']), id => NONE[id])).toBe(EMPTY_GROUPS.actions);
  });

  it('each panel names the reason in its own text; otherwise it keeps its usual one', () => {
    expect(strategyEmptyText({ noLinkedStrategy: true }, 'usual')).toBe(NO_LINKED_STRATEGY);
    expect(strategyEmptyText({}, 'usual')).toBe('usual');
    expect(strategyEmptyText(null, 'usual')).toBe('usual');
  });
});
