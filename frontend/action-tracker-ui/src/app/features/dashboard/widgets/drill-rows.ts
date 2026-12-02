import {
  MilestoneRow, ProjectRow, StrategyKpiRow, StrategyObjectiveRow, StrategyPlanRow,
} from '../../../core/models/dashboard-analytics.model';
import { DrillRow, DrillTone } from '../shared/drilldown.model';
import { pct } from '../shared/chart-theme';

// Drill-down rows of the project and strategy widgets (WO-2026-11 D-2), moved
// unchanged from the Projects and Strategy dashboards.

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

/** Drill-down row for a project. */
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
    progress: p.progress,
    link: ['/projects', p.id],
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
  };
}

export function objectiveDrillRow(o: StrategyObjectiveRow): DrillRow {
  const band = bandOf(o.avgAchievement);
  return {
    code: o.code,
    title: o.statement,
    subtitle: `${o.planName} · ${o.orgUnitName} · ${o.kpiCount} KPIs · ${o.projectCount} projects`,
    badge: o.avgAchievement == null ? 'No data yet' : pct(o.avgAchievement),
    badgeTone: kpiTone(band),
    progress: o.avgAchievement == null ? null : Math.min(100, Math.max(0, o.avgAchievement)),
    link: ['/strategy', 'objectives', o.id],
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
