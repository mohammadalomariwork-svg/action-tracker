import {
  MilestoneRow, ProjectRow, StrategyKpiRow, StrategyObjectiveRow, StrategyPlanRow,
} from '../../../core/models/dashboard-analytics.model';
import {
  PortfolioDepartmentHealthRow, PortfolioMilestoneRef, PortfolioProjectRef, RagName,
} from '../../../models/portfolio-widget.model';
import { DrillRow, DrillTone, RowDrill } from '../shared/drilldown.model';
import { pct } from '../shared/chart-theme';
import { kpiMeasuresNext, milestoneItemsNext, projectMilestonesNext } from './drill-levels';

// Drill-down rows of the project and strategy widgets (WO-2026-11 D-2), moved
// unchanged from the Projects and Strategy dashboards. WO-2026-11 D-5: each row also
// leads a level down — a project to its milestones, a milestone to its items, a KPI to
// its targets and actuals, an objective to its KPIs — with the number the level lists.

/** How a project's health reads as a colour role. */
export function healthTone(health: string): DrillTone {
  switch (health) {
    case 'OnTrack':   return 'good';
    case 'AtRisk':    return 'warn';
    case 'Delayed':   return 'bad';
    case 'Completed': return 'brand';
    default:          return 'neutral';
  }
}

/**
 * Drill-down row for a project. WO-2026-15 PC-1: the bar is Completion (the planned window passed in working days),
 * with Completion and Actions done in words under it.
 */
export function projectDrillRow(p: ProjectRow): DrillRow {
  const end = new Date(p.plannedEndDate).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
  const late = p.health === 'Delayed';
  return {
    code: p.code,
    title: p.name,
    subtitle: [p.workspaceTitle, p.projectManagerName && `PM ${p.projectManagerName}`, p.typeLabel].filter(Boolean).join(' · '),
    badge: p.healthLabel,
    badgeTone: healthTone(p.health),
    meta: late ? `${Math.abs(p.daysToEnd)}d past ${end}` : `Ends ${end}`,
    metaTone: late ? 'bad' : 'neutral',
    progress: p.timeCompletion,
    progressLabel: `Completion ${pct(p.timeCompletion)} · Actions done ${pct(p.progress)}`,
    link: ['/projects', p.id],
    next: p.milestonesTotal > 0 ? projectMilestonesNext(p.id, p.name, p.milestonesTotal) : undefined,
  };
}

export function milestoneDrillRow(m: MilestoneRow): DrillRow {
  const due = new Date(m.plannedDueDate).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
  return {
    code: m.code,
    title: m.name,
    subtitle: m.projectName,
    badge: m.isLate ? 'Late' : m.statusLabel,
    badgeTone: m.isLate ? 'bad' : 'brand',
    meta: m.isLate ? `${Math.abs(m.daysToDue)}d past ${due}` : `Due ${due}`,
    metaTone: m.isLate ? 'bad' : 'neutral',
    progress: m.completion,
    link: ['/projects', m.projectId, 'milestones', m.id],
    next: milestoneItemsNext(m.projectId, m.id, m.name),
  };
}

export function kpiTone(health: string): DrillTone {
  switch (health) {
    case 'OnTrack':  return 'good';
    case 'AtRisk':   return 'warn';
    case 'OffTrack': return 'bad';
    default:         return 'neutral';
  }
}

/** Health band for an achievement figure — same thresholds as the server. */
export function bandOf(achievement: number | null): string {
  if (achievement == null) return 'NoData';
  return achievement >= 90 ? 'OnTrack' : achievement >= 60 ? 'AtRisk' : 'OffTrack';
}

export function planTone(status: number): DrillTone {
  return status === 2 ? 'good' : status === 1 ? 'warn' : 'neutral';
}

export function kpiDrillRow(k: StrategyKpiRow): DrillRow {
  return {
    code: `${k.objectiveCode} · KPI ${k.kpiNumber}`,
    title: k.name,
    subtitle: [k.orgUnitName, k.periodLabel, k.unit].filter(Boolean).join(' · '),
    badge: k.healthLabel,
    badgeTone: kpiTone(k.health),
    meta: k.achievement == null
      ? (k.targetCount ? 'No approved actuals' : 'No targets set')
      : `${pct(k.achievement)} of target`,
    metaTone: kpiTone(k.health),
    progress: k.achievement == null ? null : Math.min(100, Math.max(0, k.achievement)),
    link: ['/strategy', 'objectives', k.objectiveId],
    next: k.targetCount + k.actualCount > 0 ? kpiMeasuresNext(k.id, k.name, k.targetCount, k.actualCount) : undefined,
  };
}

/**
 * An objective's row. Given the widget's KPI rows it leads to the objective's KPIs — its
 * `kpiCount` is the number of those rows.
 */
export function objectiveDrillRow(o: StrategyObjectiveRow, kpis?: readonly StrategyKpiRow[]): DrillRow {
  const band = bandOf(o.avgAchievement);
  return {
    code: o.code,
    title: o.statement,
    subtitle: `${o.planName} · ${o.orgUnitName} · ${o.kpiCount} KPIs · ${o.projectCount} projects`,
    badge: o.avgAchievement == null ? 'No data yet' : pct(o.avgAchievement),
    badgeTone: kpiTone(band),
    progress: o.avgAchievement == null ? null : Math.min(100, Math.max(0, o.avgAchievement)),
    link: ['/strategy', 'objectives', o.id],
    next: kpis && o.kpiCount > 0
      ? { label: `${o.kpiCount} KPI${o.kpiCount === 1 ? '' : 's'}`, request: objectiveKpisDrill(o, kpis) }
      : undefined,
  };
}

/** An objective's KPIs; the objective's own page is linked from the header (WO-2026-11 D-5, decision 5). */
export function objectiveKpisDrill(o: StrategyObjectiveRow, kpis: readonly StrategyKpiRow[]): RowDrill {
  return {
    kind: 'rows', title: o.code, subtitle: o.statement,
    headerLink: { label: 'Open this objective', link: ['/strategy', 'objectives', o.id] },
    rows: kpis.filter(k => k.objectiveId === o.id).map(kpiDrillRow),
    emptyText: 'This objective has no KPIs yet.',
  };
}

export function planDrillRow(p: StrategyPlanRow): DrillRow {
  return {
    title: p.name,
    subtitle: `${p.orgUnitName} · ${p.startYear}–${p.endYear}`,
    badge: p.statusLabel,
    badgeTone: planTone(p.status),
    meta: `${p.objectiveCount} objectives · ${p.kpiCount} KPIs`,
    link: ['/strategy', 'org-units', p.orgUnitId],
  };
}

/** Width of an achievement bar: 0–100. */
export function barWidth(achievement: number | null): number {
  return achievement == null ? 0 : Math.min(100, Math.max(0, achievement));
}

// ── WO-2026-12 W-1: the portfolio row kinds ─────────────────────────────────
// Every portfolio widget's drill-down lists its own rows through these, once (W-2 to W-5 reuse them): a project,
// a milestone, a department, a decision, a status update. RAG is shown by colour and word (the badge); "vs plan"
// compares Actions done with the planned % (AM-11), never Completion.

const day = (iso: string) => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });

/** A RAG as a colour role of the drawer (the drawer's tones are the RAG tokens' values). */
export function ragTone(rag: RagName | string | null | undefined): DrillTone {
  return rag === 'Red' ? 'bad' : rag === 'Amber' ? 'warn' : rag === 'Green' ? 'good' : 'neutral';
}

/** Working days behind (+) or ahead (−) of the baseline, in words; null without a baseline. */
export function varianceWords(days: number | null | undefined): string | null {
  if (days == null) return null;
  if (days === 0) return 'On baseline';
  const n = Math.abs(days);
  return `${n} working day${n === 1 ? '' : 's'} ${days > 0 ? 'behind' : 'ahead'}`;
}

/** "Actions done 40% · plan 55%" — or "no baseline" (AM-11). */
export function doneVsPlanWords(actionsDone: number, plannedPercent: number | null | undefined): string {
  return plannedPercent == null
    ? `Actions done ${pct(actionsDone)} · no baseline`
    : `Actions done ${pct(actionsDone)} · plan ${pct(plannedPercent)}`;
}

/** A portfolio project: RAG badge, department and type, Actions done against plan, the variance. */
export function portfolioProjectDrillRow(p: PortfolioProjectRef): DrillRow {
  const variance = varianceWords(p.varianceWorkingDays);
  return {
    code: p.code,
    title: p.name,
    subtitle: [p.departmentName, p.typeLabel, p.statusLabel].filter(Boolean).join(' · '),
    badge: p.rag,
    badgeTone: ragTone(p.rag),
    meta: variance ?? `Ends ${day(p.plannedEndDate)}`,
    metaTone: p.isBehindSchedule ? 'bad' : 'neutral',
    progress: Math.min(100, Math.max(0, p.actionsDone)),
    progressLabel: doneVsPlanWords(p.actionsDone, p.plannedPercent),
    link: ['/projects', p.id],
  };
}

/** A milestone forecast as a colour role (PortfolioRules.Forecast*): overdue red, late / at risk amber, on track / done green. */
export function forecastTone(m: Pick<PortfolioMilestoneRef, 'forecast' | 'overdue'>): DrillTone {
  if (m.overdue || m.forecast === 'Overdue') return 'bad';
  if (m.forecast === 'Late' || m.forecast === 'AtRisk' || m.forecast === 'DoneLate') return 'warn';
  if (m.forecast === 'OnTrack' || m.forecast === 'Done') return 'good';
  return 'neutral';
}

/** A portfolio milestone: gate / key mark, project, planned day and forecast. Leads to the milestone's page. */
export function portfolioMilestoneDrillRow(m: PortfolioMilestoneRef): DrillRow {
  const mark = m.isGate ? 'Gate' : m.isKeyMilestone ? 'Key milestone' : null;
  return {
    code: m.code,
    title: m.name,
    subtitle: [mark, `${m.projectCode} ${m.projectName}`, m.departmentName].filter(Boolean).join(' · '),
    badge: m.forecastLabel ?? undefined,
    badgeTone: forecastTone(m),
    meta: `Due ${day(m.plannedDueDate)}`,
    metaTone: m.overdue ? 'bad' : 'neutral',
    link: ['/projects', m.projectId, 'milestones', m.id],
  };
}

/**
 * A department of the office: its head, projects under way and RAG mix. `link` is null — what a department opens is
 * the page's (a department dashboard or this one filtered, F-8); `next` lists its projects in the drawer.
 */
export function departmentDrillRow(d: PortfolioDepartmentHealthRow, projects: readonly PortfolioProjectRef[]): DrillRow {
  const mine = projects.filter(p => p.departmentKey === d.key);
  return {
    title: d.name,
    subtitle: [d.headName && `Head ${d.headName}`, `${d.red} red · ${d.amber} amber · ${d.green} green`].filter(Boolean).join(' · '),
    badge: d.trend !== 'None' ? d.trendLabel : undefined,
    badgeTone: d.trend === 'Worse' ? 'bad' : d.trend === 'Better' ? 'good' : 'neutral',
    meta: `${d.underWay} project${d.underWay === 1 ? '' : 's'}`,
    link: null,
    next: mine.length > 0
      ? { label: `${mine.length} project${mine.length === 1 ? '' : 's'}`, request: portfolioProjectsDrill(d.name, 'Projects under way', mine) }
      : undefined,
  };
}

/** A pending decision: what it asks, its project; opens the project's Decisions view. */
export function decisionDrillRow(d: { projectId: string; projectCode: string; projectName: string; title: string; code?: string | null }): DrillRow {
  return {
    code: d.code ?? undefined,
    title: d.title,
    subtitle: `${d.projectCode} ${d.projectName}`,
    badge: 'Pending',
    badgeTone: 'warn',
    link: ['/projects', d.projectId],
    linkQuery: { view: 'decisions' },
  };
}

/** The headline of a project's last status update; opens the project's Status updates view. */
export function statusUpdateDrillRow(u: { projectId: string; projectCode: string; projectName: string; headline: string; isStale?: boolean }): DrillRow {
  return {
    title: u.headline,
    subtitle: `${u.projectCode} ${u.projectName}`,
    badge: u.isStale ? 'Stale' : undefined,
    badgeTone: u.isStale ? 'warn' : undefined,
    link: ['/projects', u.projectId],
    linkQuery: { view: 'updates' },
  };
}

/** Portfolio projects as a drawer level. */
export function portfolioProjectsDrill(title: string, subtitle: string, projects: readonly PortfolioProjectRef[]): RowDrill {
  return {
    kind: 'rows', title, subtitle, rows: projects.map(portfolioProjectDrillRow),
    emptyText: 'No project counts here.',
  };
}

/** Portfolio milestones as a drawer level. */
export function portfolioMilestonesDrill(title: string, subtitle: string, milestones: readonly PortfolioMilestoneRef[]): RowDrill {
  return {
    kind: 'rows', title, subtitle, rows: milestones.map(portfolioMilestoneDrillRow),
    emptyText: 'No milestone counts here.',
  };
}
