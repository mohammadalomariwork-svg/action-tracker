import {
  ActionsByAgeData, ActionsByDueData, ActionsByPriorityData, ActionsByTagData, ActionsByWorkspaceData, ActionsStatsData,
  ActionsStatusData, ActionsSummaryData, ActionsTrendData, BehindBaselineData, DashboardViewWidget, ProjectMilestonesData,
  ProjectRowsData, ProjectsByClassificationData, ProjectsStatsData, StrategyKpiHealthData, StrategyKpisData,
  StrategyObjectivesData, StrategyPlansData, StrategyProjectsData, StrategyStatsData, TeamData, WidgetKey,
} from '../../../models/dashboard-widget.model';
import {
  PortfolioAttentionData, PortfolioDepartmentHealthData, PortfolioStatsData, PortfolioTypeSplitData,
  PortfolioUpcomingGatesData, PortfolioWidgetFrame,
} from '../../../models/portfolio-widget.model';
import { BaselineForecastData, ProjectTableData } from '../../../models/department-view-widget.model';
import { RoadmapGanttData, RoadmapLoadData } from '../../../models/roadmap-widget.model';
import { underWay } from './project-groups';

/** Widgets that speak of the same records: their panels say "nothing to report yet" together. */
export type EmptyGroupKey = 'actions' | 'projects' | 'strategy' | 'portfolio';

export interface EmptyGroupMessage {
  icon: string;
  text: string;
  link?: { label: string; route: string };
}

/** What a group's panels are replaced with when there are no records — one line instead of a page of empty panels. */
export const EMPTY_GROUPS: Readonly<Record<EmptyGroupKey, EmptyGroupMessage>> = {
  actions:  { icon: 'bi bi-inbox',    text: 'No action items to report on yet.' },
  projects: { icon: 'bi bi-kanban',   text: 'No projects to report on yet.' },
  strategy: { icon: 'bi bi-bullseye', text: 'There are no strategic plans in your scope yet.',
              link: { label: 'Go to Strategy', route: '/strategy' } },
  portfolio: { icon: 'bi bi-building', text: 'No projects of this office to report on yet.' },
};

/**
 * WO-2026-15 DB-2 (Q11): the figures are limited to workspaces and none has a strategy in the viewer's scope — said by
 * the group's message and by each strategy panel, never everything.
 */
export const NO_LINKED_STRATEGY = 'No strategy is linked to the selected workspaces.';
const NO_LINKED_STRATEGY_GROUP: EmptyGroupMessage = { icon: 'bi bi-bullseye', text: NO_LINKED_STRATEGY };

/** A strategy panel's empty text: Q11's sentence when its workspaces have no strategy, else its own. */
export function strategyEmptyText(data: { noLinkedStrategy?: boolean } | null | undefined, usual: string): string {
  return data?.noLinkedStrategy === true ? NO_LINKED_STRATEGY : usual;
}

function noLinkedStrategy(data: { noLinkedStrategy?: boolean }): boolean {
  return data.noLinkedStrategy === true;
}

/** A widget without a rule always speaks for itself (My Actions, Team Activity, Recent Items, the risk panels). */
interface EmptyRule<T> {
  group: EmptyGroupKey;
  /** This panel has nothing to draw. Stat rows have none: they show their zeros. */
  empty?: (data: T) => boolean;
  /** The data says there are no records at all — not merely none this panel draws. */
  none?: (data: T) => boolean;
  /**
   * A stat row (it has no `empty`: it shows its zeros) that gives way with its group only when this says so — WO-2026-15
   * DB-2: the strategy row when its workspaces have no strategy (Q11), so the one sentence stands in for the zeros too.
   */
  gone?: (data: T) => boolean;
}

// eslint-disable-next-line @typescript-eslint/no-explicit-any -- the data type differs per key
const RULES: Partial<Record<WidgetKey, EmptyRule<any>>> = {
  'actions.stats':                { group: 'actions', none: (d: ActionsStatsData) => d.total === 0 },
  'actions.summary':              { group: 'actions', none: (d: ActionsSummaryData) => d.total === 0 },
  'actions.status':               { group: 'actions', empty: (d: ActionsStatusData) => d.total === 0, none: (d: ActionsStatusData) => d.total === 0 },
  'actions.created-vs-completed': { group: 'actions', empty: (d: ActionsTrendData) => d.trend.every(t => t.created === 0 && t.completed === 0) },
  'actions.by-priority':          { group: 'actions', empty: (d: ActionsByPriorityData) => noCount(d.byPriority) },
  'actions.by-due':               { group: 'actions', empty: (d: ActionsByDueData) => noCount(d.byDue) },
  'actions.by-age':               { group: 'actions', empty: (d: ActionsByAgeData) => noCount(d.byAge) },
  'actions.by-workspace':         { group: 'actions', empty: (d: ActionsByWorkspaceData) => d.byWorkspace.length === 0 },
  'actions.by-tag':               { group: 'actions', empty: (d: ActionsByTagData) => d.tags.length === 0 },
  'staff.workload':               { group: 'actions', empty: (d: TeamData) => d.team.length === 0 },

  'projects.stats':               { group: 'projects', none: (d: ProjectsStatsData) => d.total === 0 },
  'projects.health':              { group: 'projects', empty: noProjects, none: noProjects },
  'projects.status':              { group: 'projects', empty: noProjects, none: noProjects },
  'projects.type-split':          { group: 'projects', empty: noProjects, none: noProjects },
  'projects.progress-bands':      { group: 'projects', empty: (d: ProjectRowsData) => underWay(d.projects).length === 0, none: noProjects },
  'projects.health-by-workspace': { group: 'projects', empty: noProjects, none: noProjects },
  'projects.attention':           { group: 'projects', empty: noProjects, none: noProjects },
  'projects.milestones':          { group: 'projects', empty: (d: ProjectMilestonesData) => d.milestonesTotal === 0 },
  'projects.by-classification':   { group: 'projects', empty: (d: ProjectsByClassificationData) => d.groups.length === 0 },
  'projects.behind-baseline':     { group: 'projects', empty: (d: BehindBaselineData) => d.projects.length + d.milestones.length === 0 },

  'strategy.stats':               { group: 'strategy', none: (d: StrategyStatsData) => d.plans === 0, gone: noLinkedStrategy },
  'strategy.kpi-health':          { group: 'strategy', empty: (d: StrategyKpiHealthData) => d.kpiRows.length === 0, none: noLinkedStrategy },
  'strategy.objectives-ranked':   { group: 'strategy', empty: (d: StrategyObjectivesData) => d.objectiveRows.length === 0, none: noLinkedStrategy },
  'strategy.kpis-weakest':        { group: 'strategy', empty: (d: StrategyKpisData) => d.kpiRows.length === 0, none: noLinkedStrategy },
  'strategy.projects':            { group: 'strategy', empty: (d: StrategyProjectsData) => d.projectRows.length === 0, none: noLinkedStrategy },
  'strategy.plans':               { group: 'strategy', empty: (d: StrategyPlansData) => d.planRows.length === 0, none: (d: StrategyPlansData) => d.planRows.length === 0 },

  // WO-2026-12 W-1: only a Ready portfolio can be empty — otherwise each widget shows the office's sentence. The office
  // actions speak for themselves (an office may have actions and no project).
  'portfolio.stats':              { group: 'portfolio', none: (d: PortfolioStatsData) => ready(d) && d.projects.length === 0 },
  'portfolio.department-health':  { group: 'portfolio', empty: (d: PortfolioDepartmentHealthData) => ready(d) && d.departments.length === 0,
                                    none: (d: PortfolioDepartmentHealthData) => ready(d) && d.projects.length === 0 },
  'portfolio.attention':          { group: 'portfolio', empty: (d: PortfolioAttentionData) => ready(d) && d.rows.length === 0 },
  'portfolio.type-split':         { group: 'portfolio', empty: (d: PortfolioTypeSplitData) => ready(d) && d.rows.length === 0,
                                    none: (d: PortfolioTypeSplitData) => ready(d) && d.projects.length === 0 },
  'portfolio.upcoming-gates':     { group: 'portfolio', empty: (d: PortfolioUpcomingGatesData) => ready(d) && d.milestones.length === 0 },
  // WO-2026-12 W-2: the department view. The office actions list speaks for itself, like W-1's office actions.
  'portfolio.project-table':        { group: 'portfolio', empty: (d: ProjectTableData) => ready(d) && d.rows.length === 0,
                                      none: (d: ProjectTableData) => ready(d) && d.rows.length === 0 },
  'portfolio.baseline-vs-forecast': { group: 'portfolio', empty: (d: BaselineForecastData) => ready(d) && d.rows.length === 0,
                                      none: (d: BaselineForecastData) => ready(d) && d.total === 0 },
  // WO-2026-12 W-4: the office action tracker widgets speak for themselves, like the office actions of W-1 and W-2 (an
  // office may have actions and no project), so they have no rule here.
  // WO-2026-12 W-5: the roadmap. The watch-list speaks for itself ("Nothing to watch"; it carries no project count).
  'roadmap.gantt':                  { group: 'portfolio', empty: (d: RoadmapGanttData) => ready(d) && d.total === 0,
                                      none: (d: RoadmapGanttData) => ready(d) && d.total === 0 },
  'roadmap.load-by-month':          { group: 'portfolio', empty: (d: RoadmapLoadData) => ready(d) && d.rows.length === 0,
                                      none: (d: RoadmapLoadData) => ready(d) && d.rows.length === 0 },
};

function ready(data: PortfolioWidgetFrame): boolean {
  return data.state === 'Ready';
}

function noCount(slices: readonly { count: number }[]): boolean {
  return slices.every(s => s.count === 0);
}

function noProjects(data: ProjectRowsData): boolean {
  return data.total === 0;
}

/** Whether widget `key` has nothing to draw. False while there is no data (loading, failed). */
export function isWidgetEmpty(key: WidgetKey, data: unknown): boolean {
  return data != null && (RULES[key]?.empty?.(data) ?? false);
}

/**
 * The message that stands for a replaced group: its usual one, or — WO-2026-15 DB-2 (Q11) — for the strategy group
 * "No strategy is linked to the selected workspaces" when a member's data says so.
 */
export function emptyGroupMessage(
  group: EmptyGroupKey,
  widgets: readonly Pick<DashboardViewWidget, 'id' | 'widgetKey'>[],
  dataOf: (widgetId: string) => unknown,
): EmptyGroupMessage {
  const linkless = group === 'strategy' && widgets.some(w => RULES[w.widgetKey]?.group === 'strategy'
    && (dataOf(w.id) as { noLinkedStrategy?: boolean } | null | undefined)?.noLinkedStrategy === true);
  return linkless ? NO_LINKED_STRATEGY_GROUP : EMPTY_GROUPS[group];
}

/**
 * The widgets that give way to their group's one message, by id: some widget of the group
 * says there are no records at all, and none of its panels has anything to draw.
 */
export function emptyGroups(
  widgets: readonly Pick<DashboardViewWidget, 'id' | 'widgetKey'>[],
  dataOf: (widgetId: string) => unknown,
): ReadonlyMap<string, EmptyGroupKey> {
  const replaced = new Map<string, EmptyGroupKey>();
  for (const group of Object.keys(EMPTY_GROUPS) as EmptyGroupKey[]) {
    const members = widgets.filter(w => RULES[w.widgetKey]?.group === group);
    const panels  = members.filter(w => RULES[w.widgetKey]!.empty);
    const saysNone = members.some(w => {
      const data = dataOf(w.id);
      return data != null && (RULES[w.widgetKey]!.none?.(data) ?? false);
    });
    if (saysNone && panels.every(w => isWidgetEmpty(w.widgetKey, dataOf(w.id)))) {
      panels.forEach(w => replaced.set(w.id, group));
      members.filter(w => {
        const data = dataOf(w.id);
        return data != null && (RULES[w.widgetKey]!.gone?.(data) ?? false);
      }).forEach(w => replaced.set(w.id, group));
    }
  }
  return replaced;
}
