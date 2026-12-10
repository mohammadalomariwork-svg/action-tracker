import { Type } from '@angular/core';

import { WidgetKey, WidgetSettingField } from '../../../models/dashboard-widget.model';
import { DashboardWidget } from './dashboard-widget';
import { WIDGET_CATALOG } from './widget-catalog';

import { ActionsStatsWidgetComponent } from './actions/actions-stats-widget.component';
import { ActionsSummaryWidgetComponent } from './actions/actions-summary-widget.component';
import { ActionsStatusWidgetComponent } from './actions/actions-status-widget.component';
import { ActionsTrendWidgetComponent } from './actions/actions-trend-widget.component';
import { ActionsByPriorityWidgetComponent } from './actions/actions-by-priority-widget.component';
import { ActionsByDueWidgetComponent } from './actions/actions-by-due-widget.component';
import { ActionsByAgeWidgetComponent } from './actions/actions-by-age-widget.component';
import { ActionsByWorkspaceWidgetComponent } from './actions/actions-by-workspace-widget.component';
import { MyActionsWidgetComponent } from './actions/my-actions-widget.component';
import { RecentActionsWidgetComponent } from './actions/recent-actions-widget.component';
import { ActionsByTagWidgetComponent } from './actions/actions-by-tag-widget.component';
import { TeamActivityWidgetComponent } from './staff/team-activity-widget.component';
import { TeamWorkloadWidgetComponent } from './staff/team-workload-widget.component';
import { StaffOnTimeRankingWidgetComponent } from './staff/staff-on-time-ranking-widget.component';
import { StaffOverdueWidgetComponent } from './staff/staff-overdue-widget.component';
import { StaffScorecardWidgetComponent } from './staff/staff-scorecard-widget.component';
import { ProjectsStatsWidgetComponent } from './projects/projects-stats-widget.component';
import { ProjectsHealthWidgetComponent } from './projects/projects-health-widget.component';
import { ProjectsStatusWidgetComponent } from './projects/projects-status-widget.component';
import { ProjectsTypeSplitWidgetComponent } from './projects/projects-type-split-widget.component';
import { ProjectsProgressWidgetComponent } from './projects/projects-progress-widget.component';
import { ProjectsByWorkspaceWidgetComponent } from './projects/projects-by-workspace-widget.component';
import { ProjectsAttentionWidgetComponent } from './projects/projects-attention-widget.component';
import { ProjectsMilestonesWidgetComponent } from './projects/projects-milestones-widget.component';
import { ProjectsByClassificationWidgetComponent } from './projects/projects-by-classification-widget.component';
import { ProjectsPortfolioWidgetComponent } from './projects/projects-portfolio-widget.component';
import { ProjectsBehindBaselineWidgetComponent } from './projects/projects-behind-baseline-widget.component';
import { StrategyStatsWidgetComponent } from './strategy/strategy-stats-widget.component';
import { StrategyKpiHealthWidgetComponent } from './strategy/strategy-kpi-health-widget.component';
import { StrategyObjectivesWidgetComponent } from './strategy/strategy-objectives-widget.component';
import { StrategyKpisWidgetComponent } from './strategy/strategy-kpis-widget.component';
import { StrategyProjectsWidgetComponent } from './strategy/strategy-projects-widget.component';
import { StrategyPlansWidgetComponent } from './strategy/strategy-plans-widget.component';
import { RisksByRatingWidgetComponent } from './risks/risks-by-rating-widget.component';
import { RisksTopWidgetComponent } from './risks/risks-top-widget.component';
import { PortfolioStatsWidgetComponent } from './portfolio/portfolio-stats-widget.component';
import { PortfolioDepartmentHealthWidgetComponent } from './portfolio/portfolio-department-health-widget.component';
import { PortfolioAttentionWidgetComponent } from './portfolio/portfolio-attention-widget.component';
import { OfficeActionsByDepartmentWidgetComponent } from './portfolio/office-actions-by-department-widget.component';
import { PortfolioTypeSplitWidgetComponent } from './portfolio/portfolio-type-split-widget.component';
import { PortfolioUpcomingGatesWidgetComponent } from './portfolio/portfolio-upcoming-gates-widget.component';
import { PortfolioProjectTableWidgetComponent } from './department/portfolio-project-table-widget.component';
import { PortfolioBaselineForecastWidgetComponent } from './department/portfolio-baseline-forecast-widget.component';
import { OfficeActionsListWidgetComponent } from './department/office-actions-list-widget.component';
import { ProjectHeaderWidgetComponent } from './project/project-header-widget.component';
import { ProjectStatsWidgetComponent } from './project/project-stats-widget.component';
import { ProjectMilestonesWidgetComponent } from './project/project-milestones-widget.component';
import { ProjectProgressHistoryWidgetComponent } from './project/project-progress-history-widget.component';
import { ProjectDecisionsWidgetComponent } from './project/project-decisions-widget.component';
import { ProjectRisksIssuesWidgetComponent } from './project/project-risks-issues-widget.component';
import { ProjectLatestStatusWidgetComponent } from './project/project-latest-status-widget.component';
// WO-2026-12 W-4: the office action tracker
import { OfficeActionsStatsWidgetComponent } from './office/office-actions-stats-widget.component';
import { OfficeActionsTrackerWidgetComponent } from './office/office-actions-tracker-widget.component';
import { OfficeActionsByOwnerWidgetComponent } from './office/office-actions-by-owner-widget.component';
import { OfficeActionsBySourceWidgetComponent } from './office/office-actions-by-source-widget.component';
import { OfficeActionsClosedPerWeekWidgetComponent } from './office/office-actions-closed-per-week-widget.component';
import { RoadmapGanttWidgetComponent } from './roadmap/roadmap-gantt-widget.component';
import { RoadmapLoadByMonthWidgetComponent } from './roadmap/roadmap-load-by-month-widget.component';
import { RoadmapWatchListWidgetComponent } from './roadmap/roadmap-watch-list-widget.component';

/**
 * Any widget component. A widget's data type differs per key and signal inputs make
 * DashboardWidget<T> invariant in T, so the registry holds them as DashboardWidget<any>.
 */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
export type WidgetComponentType = Type<DashboardWidget<any>>;

/** What the dashboard renderer needs to place one catalogue key. */
export interface WidgetRegistration {
  key: WidgetKey;
  /** The widget: inputs `state`, `settings`, `widgetRef`; outputs `drill`, `retry`. */
  component: WidgetComponentType;
  /** Columns of a three-column grid (1–3) when the stored widget sets none. */
  defaultColSpan: number;
  /** The settings form's fields (WidgetSettingsFormComponent draws them); empty = no settings. */
  settings: WidgetSettingField[];
  /** A row of figures without a panel, so without a title of its own (WO-2026-11 D-3). */
  statRow: boolean;
}

const STAT_ROWS: ReadonlySet<WidgetKey> = new Set<WidgetKey>(
  ['actions.stats', 'actions.summary', 'projects.stats', 'projects.portfolio', 'strategy.stats', 'portfolio.stats',
   'project.stats',   // WO-2026-12 W-3
   'office.actions-stats']);   // WO-2026-12 W-4

/** The widget for each catalogue key (WO-2026-11 D-2; the three staff-performance widgets since D-5). */
const COMPONENTS: Record<WidgetKey, WidgetComponentType> = {
  'strategy.stats':               StrategyStatsWidgetComponent,
  'strategy.kpi-health':          StrategyKpiHealthWidgetComponent,
  'strategy.objectives-ranked':   StrategyObjectivesWidgetComponent,
  'strategy.kpis-weakest':        StrategyKpisWidgetComponent,
  'strategy.projects':            StrategyProjectsWidgetComponent,
  'strategy.plans':               StrategyPlansWidgetComponent,
  'projects.stats':               ProjectsStatsWidgetComponent,
  'projects.health':              ProjectsHealthWidgetComponent,
  'projects.status':              ProjectsStatusWidgetComponent,
  'projects.type-split':          ProjectsTypeSplitWidgetComponent,
  'projects.progress-bands':      ProjectsProgressWidgetComponent,
  'projects.health-by-workspace': ProjectsByWorkspaceWidgetComponent,
  'projects.attention':           ProjectsAttentionWidgetComponent,
  'projects.milestones':          ProjectsMilestonesWidgetComponent,
  'projects.by-classification':   ProjectsByClassificationWidgetComponent,
  'projects.portfolio':           ProjectsPortfolioWidgetComponent,
  'projects.behind-baseline':     ProjectsBehindBaselineWidgetComponent,
  'actions.stats':                ActionsStatsWidgetComponent,
  'actions.summary':              ActionsSummaryWidgetComponent,
  'actions.status':               ActionsStatusWidgetComponent,
  'actions.created-vs-completed': ActionsTrendWidgetComponent,
  'actions.by-priority':          ActionsByPriorityWidgetComponent,
  'actions.by-due':               ActionsByDueWidgetComponent,
  'actions.by-age':               ActionsByAgeWidgetComponent,
  'actions.by-workspace':         ActionsByWorkspaceWidgetComponent,
  'actions.my-actions':           MyActionsWidgetComponent,
  'actions.recent':               RecentActionsWidgetComponent,
  'actions.by-tag':               ActionsByTagWidgetComponent,
  'staff.team-activity':          TeamActivityWidgetComponent,
  'staff.workload':               TeamWorkloadWidgetComponent,
  'staff.on-time-ranking':        StaffOnTimeRankingWidgetComponent,
  'staff.overdue-by-person':      StaffOverdueWidgetComponent,
  'staff.scorecard':              StaffScorecardWidgetComponent,
  'risks.by-rating':              RisksByRatingWidgetComponent,
  'risks.top-open':               RisksTopWidgetComponent,
  // WO-2026-12 W-1: the portfolio overview
  'portfolio.stats':               PortfolioStatsWidgetComponent,
  'portfolio.department-health':   PortfolioDepartmentHealthWidgetComponent,
  'portfolio.attention':           PortfolioAttentionWidgetComponent,
  'office.actions-by-department':  OfficeActionsByDepartmentWidgetComponent,
  // WO-2026-12 W-3: the project drill-down
  'project.header':                ProjectHeaderWidgetComponent,
  'project.stats':                 ProjectStatsWidgetComponent,
  'project.milestones':            ProjectMilestonesWidgetComponent,
  'project.progress-history':      ProjectProgressHistoryWidgetComponent,
  'project.decisions':             ProjectDecisionsWidgetComponent,
  'project.risks-issues':          ProjectRisksIssuesWidgetComponent,
  'project.latest-status':         ProjectLatestStatusWidgetComponent,
  'portfolio.type-split':          PortfolioTypeSplitWidgetComponent,
  'portfolio.upcoming-gates':      PortfolioUpcomingGatesWidgetComponent,
  // WO-2026-12 W-2: the department view
  'portfolio.project-table':        PortfolioProjectTableWidgetComponent,
  'portfolio.baseline-vs-forecast': PortfolioBaselineForecastWidgetComponent,
  'office.actions-list':            OfficeActionsListWidgetComponent,
  // WO-2026-12 W-4: the office action tracker
  'office.actions-stats':           OfficeActionsStatsWidgetComponent,
  'office.actions-tracker':         OfficeActionsTrackerWidgetComponent,
  'office.actions-by-owner':        OfficeActionsByOwnerWidgetComponent,
  'office.actions-by-source':       OfficeActionsBySourceWidgetComponent,
  'office.actions-closed-per-week': OfficeActionsClosedPerWeekWidgetComponent,
  // WO-2026-12 W-5: the portfolio roadmap
  'roadmap.gantt':                  RoadmapGanttWidgetComponent,
  'roadmap.load-by-month':          RoadmapLoadByMonthWidgetComponent,
  'roadmap.watch-list':             RoadmapWatchListWidgetComponent,
};

/** Key → component, default column span and settings form, in catalogue (palette) order. */
export const WIDGET_REGISTRY: ReadonlyMap<WidgetKey, WidgetRegistration> = new Map(
  WIDGET_CATALOG
    .map(entry => [entry.key, {
      key: entry.key,
      component: COMPONENTS[entry.key],
      defaultColSpan: entry.defaultColSpan,
      settings: entry.settings,
      statRow: STAT_ROWS.has(entry.key),
    }]));

/** The registration of `key`, or null for a key the client does not know. */
export function widgetRegistration(key: string): WidgetRegistration | null {
  return WIDGET_REGISTRY.get(key as WidgetKey) ?? null;
}
