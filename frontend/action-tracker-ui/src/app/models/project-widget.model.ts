// WO-2026-12 W-3 — the data of the project drill-down widgets (ProjectWidgetDtos.cs). One project of the office's
// portfolio: the dashboard context's project (F-8). Every figure, flag and band is the server's (ProjectWidgetRules,
// PortfolioRules); the client formats and draws. "Actions done" is ProjectRules.Progress and every "vs plan" compares it
// with the planned % (AM-11); Completion is a third figure of its own, never compared with plan.
// Dates are ISO strings (`yyyy-MM-dd` for a week ending); null properties are left out by the API.

import { DashboardRiskRow } from './dashboard-widget.model';
import { PortfolioWidgetFrame, RagName } from './portfolio-widget.model';

/** Shown — the figures; ChooseProject — no project in the context; ProjectUnavailable — asked, not one of the viewer's. */
export type ProjectWidgetState = 'Shown' | 'ChooseProject' | 'ProjectUnavailable';

/** The project a widget shows. */
export interface ProjectWidgetProject {
  id: string;
  code: string;
  name: string;
  /** `ProjectStatus` number, and its words. */
  status: number;
  statusLabel: string;
  /** Missing for a project without a RAG (only Active and On Hold have one). */
  rag?: RagName | null;
  departmentKey?: string | null;
  departmentName?: string | null;
}

/** What every project widget carries besides its figures. `projectState` is missing while the office is not Ready. */
export interface ProjectWidgetFrame extends PortfolioWidgetFrame {
  projectState?: ProjectWidgetState | null;
  projectMessage?: string | null;
  project?: ProjectWidgetProject | null;
}

/** The buttons of `project.header` (the setting's values). */
export type ProjectHeaderButton = 'open' | 'request' | 'assign';

export interface ProjectHeaderWidgetData extends ProjectWidgetFrame {
  buttons: ProjectHeaderButton[];
  objectiveId?: string | null;
  objectiveCode?: string | null;
  objectiveName?: string | null;
  plannedEndDate: string;
  baselineEndDate?: string | null;
  varianceWorkingDays?: number | null;
  lastStatusUpdateAt?: string | null;
  lastReportDate?: string | null;
  daysSinceStatusUpdate?: number | null;
  isStale: boolean;
  staleDays?: number | null;
  canRequestStatusUpdate: boolean;
  canManageItems: boolean;
}

/** The tiles of `project.stats` (the setting's values). */
export type ProjectStatsTile = 'doneVsPlan' | 'completion' | 'lastUpdate' | 'forecast' | 'milestones' | 'actions' | 'risks';

/** One milestone of the shown project (ProjectMilestoneRow). */
export interface ProjectMilestoneWidgetRow {
  id: string;
  code: string;
  name: string;
  /** Missing = "No phase". */
  phaseLabel?: string | null;
  isGate: boolean;
  isKeyMilestone: boolean;
  isGeneral: boolean;
  /** `MilestoneStatus` number (3 Completed), and its words. */
  status: number;
  statusLabel: string;
  completion: number;
  plannedDueDate: string;
  baselineDueDate?: string | null;
  actualCompletionDate?: string | null;
  addedAfterApproval: boolean;
  /** PortfolioRules.Forecast* (`Done`, `DoneLate`, `OnTrack`, `AtRisk`, `Late`, `Overdue` …) and its words. */
  forecast?: string | null;
  forecastLabel?: string | null;
  varianceWorkingDays?: number | null;
}

export interface ProjectStatsWidgetData extends ProjectWidgetFrame {
  tiles: ProjectStatsTile[];
  actionsDone: number;
  plannedPercent?: number | null;
  gapPoints?: number | null;
  completion: number;
  lastStatusUpdateAt?: string | null;
  daysSinceStatusUpdate?: number | null;
  isStale: boolean;
  staleDays?: number | null;
  forecastDate?: string | null;
  forecastVarianceWorkingDays?: number | null;
  forecastIsActual: boolean;
  baselineEndDate?: string | null;
  milestonesTotal: number;
  milestonesDone: number;
  milestonesLate: number;
  milestonesAtRisk: number;
  actionsOpen: number;
  actionsOverdue: number;
  activeRisks: number;
  activeIssues: number;
  highRisks: number;
  milestones: ProjectMilestoneWidgetRow[];
}

export interface ProjectMilestonesWidgetData extends ProjectWidgetFrame {
  keyOnly: boolean;
  showPhase: boolean;
  hasBaseline: boolean;
  milestones: ProjectMilestoneWidgetRow[];
}

/** One week: recorded by the weekly snapshot (F-7), the live current week, or missing (neither). */
export interface ProjectHistoryWeek {
  weekEnding: string;
  recorded: boolean;
  live: boolean;
  actionsDone?: number | null;
  plannedPercent?: number | null;
  rag?: RagName | null;
}

export interface ProjectProgressHistoryData extends ProjectWidgetFrame {
  weeks: number;
  from: string;
  to: string;
  /** "History starts …": the recorded weeks do not reach the window's first week. */
  historyStartsOn?: string | null;
  points: ProjectHistoryWeek[];
}

export interface ProjectDecisionWidgetRow {
  id: string;
  code: string;
  title: string;
  projectId: string;
  projectCode: string;
  projectName: string;
  raisedAt: string;
  daysPending: number;
  impactIfLate?: string | null;
  neededByDate?: string | null;
  isOld: boolean;
  isOverdue: boolean;
  ownerName: string;
  isMine: boolean;
  canDecide: boolean;
}

export interface ProjectDecisionsWidgetData extends ProjectWidgetFrame {
  onlyMine: boolean;
  /** No project chosen: every project of the office, with a project column. */
  acrossPortfolio: boolean;
  decisionOldAfterDays: number;
  total: number;
  old: number;
  overdue: number;
  decisions: ProjectDecisionWidgetRow[];
}

/** The risk kinds of `project.risks-issues` (the setting's values, `RiskKind` names). */
export type ProjectRiskKindName = 'Risk' | 'Issue';

export interface ProjectRiskWidgetRow extends DashboardRiskRow {
  kind: ProjectRiskKindName;
  mitigation?: string | null;
}

export interface ProjectRisksIssuesData extends ProjectWidgetFrame {
  kinds: ProjectRiskKindName[];
  total: number;
  risks: number;
  issues: number;
  rows: ProjectRiskWidgetRow[];
}

export interface ProjectLatestStatusData extends ProjectWidgetFrame {
  lines: number;
  updateId?: string | null;
  reportDate?: string | null;
  submittedAt?: string | null;
  authorName?: string | null;
  done?: string | null;
  next?: string | null;
  blockers?: string | null;
  headlineIssue?: string | null;
  askOfSponsor?: string | null;
  isWatched: boolean;
  daysSinceStatusUpdate?: number | null;
  isStale: boolean;
  staleDays?: number | null;
  lastRequestAt?: string | null;
  lastRequestedByName?: string | null;
}
