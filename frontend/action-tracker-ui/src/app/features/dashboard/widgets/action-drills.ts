import { ActionStatus } from '../../../core/models/action-item.model';
import { ActionDrill } from '../shared/drilldown.model';
import { RankedItem } from '../shared/ranked-bars.component';

// Drill-downs into action items (WO-2026-11 D-2), as the Overview and the Action
// Items dashboard opened them. The filters are the server's list filters, which
// count by the same rules as the dashboards (DashboardRules.cs), so a list matches
// the figure it came from.

export const allActions = (): ActionDrill =>
  ({ kind: 'actions', scope: 'all', title: 'All action items', filter: {} });

export const openActions = (): ActionDrill =>
  ({ kind: 'actions', scope: 'all', title: 'Open action items',
     subtitle: 'To do, in progress, in review or overdue', filter: { openOnly: true } });

export const completedActions = (): ActionDrill =>
  ({ kind: 'actions', scope: 'all', title: 'Completed action items', filter: { status: ActionStatus.Done } });

export const overdueActions = (): ActionDrill =>
  ({ kind: 'actions', scope: 'all', title: 'Overdue action items',
     subtitle: 'Open and past their due date', filter: { overdueOnly: true } });

export const escalatedActions = (): ActionDrill =>
  ({ kind: 'actions', scope: 'all', title: 'Escalated action items', filter: { isEscalated: true } });

/** The items assigned to one person (a team row), grouped by status (WO-2026-11 D-5, decision 4). */
export const memberActions = (item: RankedItem): ActionDrill =>
  ({ kind: 'actions', scope: 'all', title: item.label,
     subtitle: `${item.total} action items assigned`, filter: { assigneeId: item.id }, groupByStatus: true });

/** One workspace's items (a by-workspace row). */
export const workspaceActions = (item: RankedItem): ActionDrill =>
  ({ kind: 'actions', scope: 'all', title: item.label,
     subtitle: `${item.total} action items in this workspace`, filter: { workspaceId: item.id } });
