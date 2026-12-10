// Test data for the widget specs (WO-2026-11 D-2): one sample of each widget's data,
// shaped like the widget data route's response. Not imported by the application.
import {
  ActionItemsDashboard, MyActionsDashboard, ProjectRow, ProjectsDashboard, StrategyDashboard,
} from '../../../../core/models/dashboard-analytics.model';
import { ActionItem } from '../../../../core/models/action-item.model';
import { WidgetKey } from '../../../../models/dashboard-widget.model';
import D5 from './api-fixtures-d5.json';
import { w1 } from '../../../../shared/testing/w1-fixtures';
import { w2 } from '../../../../shared/testing/w2-fixtures';
import { w3 } from '../../../../shared/testing/w3-fixtures';
import { w4 } from '../../../../shared/testing/w4-fixtures';
import { w5 } from '../../../../shared/testing/w5-fixtures';

const W1 = w1();
const W2 = w2();
const W3 = w3();   // WO-2026-12 W-3
const W4 = w4();   // WO-2026-12 W-4
const W5 = w5();   // WO-2026-12 W-5

const slices = (pairs: [string, string, number][]) => pairs.map(([key, label, count]) => ({ key, label, count }));

export const ACTIONS: ActionItemsDashboard = {
  total: 40, open: 25, completed: 12, overdue: 6, escalated: 2, standalone: 10, projectLinked: 30, completionRate: 30, onTimeRate: 75.5,
  byStatus: slices([['1', 'To Do', 10], ['2', 'In Progress', 8], ['4', 'Done', 12], ['5', 'Overdue', 4]]),
  byPriority: slices([['4', 'Critical', 3], ['3', 'High', 7], ['2', 'Medium', 10], ['1', 'Low', 5]]),
  byDue: slices([['overdue', 'Overdue', 6], ['next7', 'Next 7 days', 9], ['next30', 'Next 30 days', 5], ['later', 'Later', 5]]),
  byAge: slices([['0-7', '0–7 days', 5], ['8-30', '8–30 days', 10], ['31-90', '31–90 days', 7], ['90+', 'Over 90 days', 3]]),
  trend: Array.from({ length: 12 }, (_, i) => ({ weekStart: `2026-09-${10 + i}`, label: `W${i + 1}`, created: i, completed: i + 1 })),
  byWorkspace: Array.from({ length: 12 }, (_, i) => ({ workspaceId: `W${i}`, title: `Workspace ${i}`, total: 20 - i, open: 10, completed: 8, overdue: 2 })),
  team: Array.from({ length: 12 }, (_, i) => ({ userId: `U${i}`, userName: `Person ${i}`, total: 15 - i, open: 6, inProgress: 2, completed: 5, overdue: 1, completionRate: 33 })),
};

export const MINE: MyActionsDashboard = {
  total: 9, open: 5, completed: 3, overdue: 1, dueThisWeek: 2, completionRate: 33.3,
  byStatus: slices([['1', 'To Do', 3], ['4', 'Done', 3], ['5', 'Overdue', 1]]),
  byPriority: slices([['4', 'Critical', 1], ['2', 'Medium', 4]]),
  byDue: slices([['overdue', 'Overdue', 1], ['next7', 'Next 7 days', 2]]),
};

export function projectRow(i: number, over: Partial<ProjectRow> = {}): ProjectRow {
  return {
    id: `P${i}`, code: `PRJ-${i}`, name: `Project ${i}`, workspaceId: `W${i % 3}`, workspaceTitle: `Workspace ${i % 3}`, status: 2, statusLabel: 'Active',
    projectType: i % 2 ? 2 : 1, typeLabel: i % 2 ? 'Strategic' : 'Operational', priority: 2, priorityLabel: 'Medium', projectManagerName: 'Lena Lead',
    strategicObjectiveId: null, plannedStartDate: '2026-01-01T00:00:00', plannedEndDate: '2026-12-31T00:00:00', progress: 10 * i, timeCompletion: 5 * i + 2.5,
    actionsTotal: 4, actionsDone: 1, actionsOverdue: 0, milestonesTotal: 2, milestonesDone: 1, milestonesDelayed: 0,
    health: ['OnTrack', 'AtRisk', 'Delayed', 'Completed'][i % 4] as ProjectRow['health'], healthLabel: ['On track', 'At risk', 'Delayed', 'Completed'][i % 4], daysToEnd: 30,
    ...over,
  };
}

export const PROJECTS: ProjectsDashboard = {
  total: 12, active: 9, completed: 3, onTrack: 3, atRisk: 3, delayed: 3, avgProgress: 40,
  milestonesTotal: 20, milestonesCompleted: 8, milestonesDelayed: 2, milestonesDueSoon: 3,
  projects: Array.from({ length: 12 }, (_, i) => projectRow(i)),
  milestones: Array.from({ length: 11 }, (_, i) => ({ id: `M${i}`, code: `MS-${i}`, name: `Milestone ${i}`, projectId: `P${i}`, projectName: `Project ${i}`,
    status: 1, statusLabel: 'Not Started', plannedDueDate: '2026-12-20T00:00:00', completion: 10, isLate: i % 2 === 0, daysToDue: i % 2 === 0 ? -3 : 9 })),
};

export const STRATEGY: StrategyDashboard = {
  year: 2025, plans: 2, objectives: 8, kpis: 10, kpisWithData: 7, strategicProjects: 10, strategicProjectsCompleted: 1, actualsPendingApproval: 2, avgAchievement: 71.2,
  actualsByStatus: [],
  planRows: [
    { id: 'SP1', name: 'Plan A', orgUnitId: 'OU1', orgUnitName: 'Unit A', status: 2, statusLabel: 'Approved', startYear: 2025, endYear: 2029, objectiveCount: 4, kpiCount: 5, avgAchievement: 80 },
    { id: 'SP2', name: 'Plan B', orgUnitId: 'OU2', orgUnitName: 'Unit B', status: 1, statusLabel: 'Pending Approval', startYear: 2026, endYear: 2030, objectiveCount: 4, kpiCount: 5, avgAchievement: null },
  ],
  objectiveRows: Array.from({ length: 8 }, (_, i) => ({ id: `O${i}`, code: `SO-00${i}`, statement: `Objective ${i}`, planId: 'SP1', planName: 'Plan A', orgUnitId: 'OU1',
    orgUnitName: 'Unit A', kpiCount: 2, kpisOnTrack: 1, kpisAtRisk: 0, kpisOffTrack: 1, kpisNoData: 0, avgAchievement: 60 + i, projectCount: 1, projectsCompleted: 0, avgProjectProgress: 20 })),
  kpiRows: Array.from({ length: 10 }, (_, i) => ({ id: `K${i}`, kpiNumber: i, name: `KPI ${i}`, unit: '%', periodLabel: 'Quarterly', objectiveId: `O${i % 8}`, objectiveCode: `SO-00${i % 8}`,
    planId: 'SP1', orgUnitId: 'OU1', orgUnitName: 'Unit A', targetCount: 4, actualCount: 2, achievement: i < 3 ? null : 50 + i * 5,
    health: (i < 3 ? 'NoData' : 50 + i * 5 >= 90 ? 'OnTrack' : 50 + i * 5 >= 60 ? 'AtRisk' : 'OffTrack') as 'NoData', healthLabel: 'x' })),
  projectRows: Array.from({ length: 10 }, (_, i) => projectRow(i, { id: `SPR${i}`, projectType: 2, typeLabel: 'Strategic' })),
};

export function actionItem(i: number): ActionItem {
  return {
    id: `A${i}`, actionId: `ACT-${i}`, title: `Item ${i}`, description: '', workspaceId: 'W1', workspaceTitle: 'Workspace 1',
    assignees: [{ userId: 'U1', fullName: 'Person One', email: 'p@ku' }], priority: 2, status: 1, dueDate: '2026-12-20T00:00:00',
    isOpen: true, isOverdue: false, daysUntilDue: 5, isEscalated: false, progress: 0,
  } as unknown as ActionItem;
}

/** One sample of each widget's data, as GET /api/dashboards/{id}/data returns it. */
export const WIDGET_DATA: Record<string, unknown> = {
  'strategy.stats': STRATEGY,
  'strategy.kpi-health': { year: STRATEGY.year, avgAchievement: STRATEGY.avgAchievement, kpiRows: STRATEGY.kpiRows },
  'strategy.objectives-ranked': { year: STRATEGY.year, objectiveRows: STRATEGY.objectiveRows, kpiRows: STRATEGY.kpiRows },
  'strategy.kpis-weakest': { year: STRATEGY.year, kpiRows: STRATEGY.kpiRows },
  'strategy.projects': { projectRows: STRATEGY.projectRows },
  'strategy.plans': { planRows: STRATEGY.planRows },
  'projects.stats': PROJECTS,
  'projects.health': { total: PROJECTS.total, projects: PROJECTS.projects },
  'projects.status': { total: PROJECTS.total, projects: PROJECTS.projects },
  'projects.type-split': { total: PROJECTS.total, projects: PROJECTS.projects },
  'projects.progress-bands': { total: PROJECTS.total, projects: PROJECTS.projects },
  'projects.health-by-workspace': { total: PROJECTS.total, projects: PROJECTS.projects },
  'projects.attention': { total: PROJECTS.total, projects: PROJECTS.projects },
  'projects.milestones': PROJECTS,
  'projects.by-classification': {
    groups: [
      { classificationId: 'C1', name: 'Infrastructure', isActive: true, workspaceId: 'W0', workspaceTitle: 'Workspace 0', total: 2, completed: 0, onTrack: 1, atRisk: 1, delayed: 0, notUnderWay: 0, projectIds: ['P0', 'P1'] },
      { classificationId: 'C2', name: 'Old scheme', isActive: false, workspaceId: 'W1', workspaceTitle: 'Workspace 1', total: 1, completed: 0, onTrack: 0, atRisk: 0, delayed: 1, notUnderWay: 0, projectIds: ['P2'] },
      { classificationId: null, name: 'Not classified', isActive: true, workspaceId: null, workspaceTitle: null, total: 1, completed: 1, onTrack: 0, atRisk: 0, delayed: 0, notUnderWay: 0, projectIds: ['P3'] },
    ],
    projects: PROJECTS.projects.slice(0, 4),
  },
  'projects.portfolio': { totalWorkspaces: 5, activeWorkspaces: 4, strategicProjects: 3, operationalProjects: 7, standaloneActionItems: 1, projectActionItems: 2,
    strategicActionItems: 3, projectCompletionRate: 44.6, projectOnTimeDeliveryRate: 70.4, standaloneCompletionRate: 1, standaloneOnTimeDeliveryRate: 1 },
  'projects.behind-baseline': {
    projects: [
      { id: 'P1', code: 'PRJ-1', name: 'Project 1', workspaceId: 'W1', workspaceTitle: 'Workspace 1', status: 2, statusLabel: 'Active', baselineEndDate: '2026-10-01T00:00:00', plannedEndDate: '2026-11-15T00:00:00', slipDays: 45 },
      { id: 'P2', code: 'PRJ-2', name: 'Project 2', workspaceId: 'W1', workspaceTitle: 'Workspace 1', status: 3, statusLabel: 'On Hold', baselineEndDate: '2026-10-01T00:00:00', plannedEndDate: '2026-10-11T00:00:00', slipDays: 10 },
    ],
    milestones: [
      { id: 'M1', code: 'MS-1', name: 'Milestone 1', projectId: 'P1', projectCode: 'PRJ-1', projectName: 'Project 1', status: 2, statusLabel: 'In Progress', baselineDueDate: '2026-09-01T00:00:00', plannedDueDate: '2026-09-21T00:00:00', slipDays: 20 },
      { id: 'M2', code: 'MS-2', name: 'Milestone 2', projectId: 'P2', projectCode: 'PRJ-2', projectName: 'Project 2', status: 1, statusLabel: 'Not Started', baselineDueDate: '2026-09-01T00:00:00', plannedDueDate: '2026-09-11T00:00:00', slipDays: 10 },
    ],
  },
  'actions.stats': ACTIONS,
  'actions.summary': ACTIONS,
  'actions.status': ACTIONS,
  'actions.created-vs-completed': { trend: ACTIONS.trend },
  'actions.by-priority': { byPriority: ACTIONS.byPriority },
  'actions.by-due': { byDue: ACTIONS.byDue },
  'actions.by-age': { byAge: ACTIONS.byAge },
  'actions.by-workspace': { byWorkspace: ACTIONS.byWorkspace },
  'actions.my-actions': MINE,
  'actions.recent': { items: [actionItem(1), actionItem(2), actionItem(3)] },
  'actions.by-tag': { tags: Array.from({ length: 10 }, (_, i) => ({ tagId: `T${i}`, name: i < 2 ? 'urgent' : `tag ${i}`, workspaceId: `W${i}`, workspaceTitle: `Workspace ${i}`,
    total: 12 - i, open: 6, completed: 4, overdue: 2 })) },
  'staff.team-activity': { team: ACTIONS.team },
  'staff.workload': { team: ACTIONS.team },
  // WO-2026-11 D-5: generated from the DTOs with the API's JSON options (api-fixtures-d5.json)
  'staff.on-time-ranking': D5.staffRanking,
  'staff.scorecard': D5.staffPerformance,
  'staff.overdue-by-person': D5.staffOverdue,
  'risks.by-rating': {
    total: 3, byRating: slices([['0', 'Critical', 1], ['1', 'High', 1], ['2', 'Medium', 1], ['3', 'Low', 0]]),
    risks: [
      { id: 'R1', code: 'RISK-001', title: 'Data loss', projectId: 'P1', projectCode: 'PRJ-1', projectName: 'Project 1', workspaceTitle: 'Workspace 1', rating: 0, ratingLabel: 'Critical', score: 20, status: 0, statusLabel: 'Open', dueDate: '2026-11-01T00:00:00', isOverdue: true, ownerName: 'Person One' },
      { id: 'R2', code: 'RISK-002', title: 'Vendor delay', projectId: 'P1', projectCode: 'PRJ-1', projectName: 'Project 1', workspaceTitle: 'Workspace 1', rating: 1, ratingLabel: 'High', score: 12, status: 1, statusLabel: 'Mitigating', dueDate: null, isOverdue: false, ownerName: null },
      { id: 'R3', code: 'RISK-003', title: 'Budget', projectId: 'P2', projectCode: 'PRJ-2', projectName: 'Project 2', workspaceTitle: 'Workspace 1', rating: 2, ratingLabel: 'Medium', score: 6, status: 2, statusLabel: 'Accepted', dueDate: '2027-01-10T00:00:00', isOverdue: false, ownerName: null },
    ],
  },
  'risks.top-open': {
    total: 10,
    risks: Array.from({ length: 10 }, (_, i) => ({ id: `R${i}`, code: `RISK-00${i}`, title: `Risk ${i}`, projectId: 'P1', projectCode: 'PRJ-1', projectName: 'Project 1',
      workspaceTitle: 'Workspace 1', rating: i % 4, ratingLabel: ['Critical', 'High', 'Medium', 'Low'][i % 4], score: 25 - i, status: 0, statusLabel: 'Open',
      dueDate: i % 3 ? '2027-01-10T00:00:00' : null, isOverdue: false, ownerName: null })),
  },
  // WO-2026-12 W-1: generated from the DTOs with the API's JSON options (api-fixtures-w1.json)
  'portfolio.stats': W1.stats,
  'portfolio.department-health': W1.departmentHealth,
  'portfolio.attention': W1.attention,
  'office.actions-by-department': W1.officeActions,
  'portfolio.type-split': W1.typeSplit,
  'portfolio.upcoming-gates': W1.gates,
  // WO-2026-12 W-2: the department view
  'portfolio.project-table': W2.table,
  'portfolio.baseline-vs-forecast': W2.chart,
  'office.actions-list': W2.officeList,
  // WO-2026-12 W-3: generated from the DTOs with the API's JSON options (api-fixtures-w3.json)
  'project.header': W3.header,
  'project.stats': W3.stats,
  'project.milestones': W3.milestones,
  'project.progress-history': W3.history,
  'project.decisions': W3.decisions,
  'project.risks-issues': W3.risks,
  'project.latest-status': W3.latest,
  // WO-2026-12 W-4: generated from the DTOs with the API's JSON options (api-fixtures-w4.json)
  'office.actions-stats': W4.stats,
  'office.actions-tracker': W4.tracker,
  'office.actions-by-owner': W4.byOwner,
  'office.actions-by-source': W4.bySource,
  'office.actions-closed-per-week': W4.closedPerWeek,
  // WO-2026-12 W-5: generated from the DTOs with the API's JSON options (api-fixtures-w5.json)
  'roadmap.gantt': W5.gantt,
  'roadmap.load-by-month': W5.load,
  'roadmap.watch-list': W5.watch,
};

export const DATA_KEYS = Object.keys(WIDGET_DATA) as WidgetKey[];

/** The same widgets' data for someone without a single record (WO-2026-11 D-3). */
export const NO_RECORDS: Record<string, unknown> = {
  'actions.stats': { total: 0 }, 'actions.summary': { total: 0 }, 'actions.status': { total: 0, byStatus: [] },
  'actions.created-vs-completed': { trend: [{ created: 0, completed: 0 }] }, 'actions.by-priority': { byPriority: [{ count: 0 }] },
  'actions.by-due': { byDue: [{ count: 0 }] }, 'actions.by-age': { byAge: [] }, 'actions.by-workspace': { byWorkspace: [] },
  'actions.by-tag': { tags: [] }, 'staff.workload': { team: [] }, 'staff.team-activity': { team: [] },
  'projects.stats': { total: 0 }, 'projects.health': { total: 0, projects: [] }, 'projects.status': { total: 0, projects: [] },
  'projects.type-split': { total: 0, projects: [] }, 'projects.progress-bands': { total: 0, projects: [] },
  'projects.health-by-workspace': { total: 0, projects: [] }, 'projects.attention': { total: 0, projects: [] },
  'projects.milestones': { milestonesTotal: 0, milestones: [] }, 'projects.by-classification': { groups: [], projects: [] },
  'projects.behind-baseline': { projects: [], milestones: [] },
  'strategy.stats': { plans: 0 }, 'strategy.kpi-health': { kpiRows: [] }, 'strategy.objectives-ranked': { objectiveRows: [], kpiRows: [] },
  'strategy.kpis-weakest': { kpiRows: [] }, 'strategy.projects': { projectRows: [] }, 'strategy.plans': { planRows: [] },
  // WO-2026-12 W-1: a Ready office without a project (the office actions always draw their total row)
  'portfolio.stats': { ...W1.stats, projects: [], milestones: [] },
  'portfolio.department-health': { ...W1.departmentHealth, departments: [], projects: [], milestones: [] },
  'portfolio.attention': { ...W1.attention, rows: [], total: 0 },
  'portfolio.type-split': { ...W1.typeSplit, rows: [], projects: [] },
  'portfolio.upcoming-gates': W1.gatesNone,
  // WO-2026-12 W-2: a Ready office without a project (the office actions list says it has none)
  'portfolio.project-table': { ...W2.table, rows: [], total: 0 },
  'portfolio.baseline-vs-forecast': W2.chartNone,
  // WO-2026-12 W-3: a project without milestones, decisions, risks or a status update
  'project.milestones': { ...W3.milestones, milestones: [] },
  'project.decisions': W3.decisionsNone,
  'project.risks-issues': W3.risksNone,
  'project.latest-status': W3.latestNone,
  // WO-2026-12 W-4: an office without an open action (the other W-4 widgets always draw their rows)
  'office.actions-by-owner': W4.byOwnerNone,
  // WO-2026-12 W-5: a Ready office without a project under way
  'roadmap.gantt': W5.ganttNone,
  'roadmap.load-by-month': W5.loadNone,
  'roadmap.watch-list': W5.watchNone,
};
