import { ProjectRow } from '../../../core/models/dashboard-analytics.model';
import { LegendItem } from '../shared/dash-legend.component';
import { RankedItem } from '../shared/ranked-bars.component';
import { RowDrill } from '../shared/drilldown.model';
import { BRAND, HEALTH_COLOR, PROJECT_STATUS_COLOR, TONE } from '../shared/chart-theme';
import { projectDrillRow } from './drill-rows';
import { labelOf } from './widget-charts';

// The project widgets group the project rows the server returns, in the browser, as
// the Projects dashboard did (WO-2026-11 D-2) — so a drill-down lists exactly what a
// segment counted. Moved unchanged from projects-dashboard.component.ts.

const HEALTH_ORDER = ['OnTrack', 'AtRisk', 'Delayed', 'Completed', 'OnHold', 'NotStarted', 'Cancelled'];
const TYPE_COLOR: Record<string, string> = { '2': BRAND.royal, '1': BRAND.sky };   // Strategic, Operational

export const PROGRESS_BANDS = [
  { key: '0-25',   label: '0–25%',   min: 0,     max: 25,    color: TONE.bad },
  { key: '26-50',  label: '26–50%',  min: 25.01, max: 50,    color: TONE.warn },
  { key: '51-75',  label: '51–75%',  min: 50.01, max: 75,    color: BRAND.sky },
  { key: '76-99',  label: '76–99%',  min: 75.01, max: 99.99, color: BRAND.blue },
  { key: '100',    label: '100%',    min: 100,   max: 100,   color: TONE.good },
];

function group(
  rows: ProjectRow[], keyOf: (p: ProjectRow) => string, labelOfRow: (p: ProjectRow) => string,
  colors: Record<string, string>, order?: string[],
): LegendItem[] {
  const map = new Map<string, LegendItem>();
  for (const p of rows) {
    const key = keyOf(p);
    const item = map.get(key) ?? { key, label: labelOfRow(p), count: 0, color: colors[key] ?? TONE.neutral };
    item.count++;
    map.set(key, item);
  }
  const items = [...map.values()];
  return order
    ? items.sort((a, b) => order.indexOf(a.key) - order.indexOf(b.key))
    : items.sort((a, b) => b.count - a.count);
}

export const healthLegend = (rows: ProjectRow[]) =>
  group(rows, p => p.health, p => p.healthLabel, HEALTH_COLOR, HEALTH_ORDER);
export const statusLegend = (rows: ProjectRow[]) =>
  group(rows, p => String(p.status), p => p.statusLabel, PROJECT_STATUS_COLOR);
export const typeLegend = (rows: ProjectRow[]) =>
  group(rows, p => String(p.projectType), p => p.typeLabel, TYPE_COLOR);

/** Active and on-hold projects. */
export const underWay = (rows: ProjectRow[]) => rows.filter(p => p.status === 2 || p.status === 3);

export function progressLegend(rows: ProjectRow[]): LegendItem[] {
  const active = underWay(rows);
  return PROGRESS_BANDS.map(b => ({
    key: b.key, label: b.label, color: b.color,
    count: active.filter(p => p.progress >= b.min && p.progress <= b.max).length,
  }));
}

/** One row per workspace with its projects by health, most projects first. */
export function workspaceHealthItems(rows: ProjectRow[]): RankedItem[] {
  const map = new Map<string, { label: string; rows: ProjectRow[] }>();
  for (const p of rows) {
    const entry = map.get(p.workspaceId) ?? { label: p.workspaceTitle, rows: [] };
    entry.rows.push(p);
    map.set(p.workspaceId, entry);
  }
  return [...map.entries()]
    .map(([id, e]) => {
      const count = (h: string) => e.rows.filter(p => p.health === h).length;
      const done = count('Completed'), risk = count('AtRisk'), late = count('Delayed'), ok = count('OnTrack');
      return {
        id, label: e.label, total: e.rows.length,
        segments: [
          { value: done, tone: 'brand' as const, label: 'Completed' },
          { value: ok,   tone: 'good'  as const, label: 'On track' },
          { value: risk, tone: 'warn'  as const, label: 'At risk' },
          { value: late, tone: 'bad'   as const, label: 'Delayed' },
          { value: e.rows.length - done - ok - risk - late, tone: 'neutral' as const, label: 'Not under way' },
        ],
      };
    })
    .sort((a, b) => b.total - a.total || a.label.localeCompare(b.label));
}

// ── Drill-downs ────────────────────────────────────────────────────────────

export function projectsDrill(title: string, rows: ProjectRow[], subtitle?: string): RowDrill {
  return { kind: 'rows', title, subtitle, rows: rows.map(projectDrillRow), emptyText: 'No projects match.' };
}

export function healthDrill(rows: ProjectRow[], key: string): RowDrill {
  const subtitle = key === 'Delayed' ? 'Active and past the planned end date'
    : key === 'AtRisk' ? 'Active with overdue action items or late milestones' : undefined;
  return projectsDrill(`${labelOf(healthLegend(rows), key)} projects`, rows.filter(p => p.health === key), subtitle);
}

export const allProjectsDrill = (rows: ProjectRow[]) => projectsDrill('All projects', rows);
