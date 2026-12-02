import { ChartData } from 'chart.js';

import { ChartSlice } from '../../../core/models/dashboard-analytics.model';
import { LegendItem } from '../shared/dash-legend.component';
import { RankedItem } from '../shared/ranked-bars.component';
import { TONE } from '../shared/chart-theme';

// Chart data of the dashboard widgets (WO-2026-11 D-2), as the pages built it.

/** Legend items (also the keyboard route into a chart) from server slices. */
export function legendOf(slices: ChartSlice[] | undefined, colors: Record<string, string>): LegendItem[] {
  return (slices ?? []).map(s => ({ ...s, color: colors[s.key] ?? TONE.neutral }));
}

/** The label of a legend item, or its key when the legend has none. */
export function labelOf(items: LegendItem[], key: string): string {
  return items.find(i => i.key === key)?.label ?? key;
}

export function doughnutData(items: LegendItem[]): ChartData<'doughnut'> {
  return {
    labels: items.map(i => i.label),
    datasets: [{ data: items.map(i => i.count), backgroundColor: items.map(i => i.color), borderWidth: 0, spacing: 2, hoverOffset: 6 }],
  };
}

/** One bar per legend item. The Overview drew thinner bars (34) than the deeper dashboards (46). */
export function barData(items: LegendItem[], maxBarThickness = 46): ChartData<'bar'> {
  return {
    labels: items.map(i => i.label),
    datasets: [{ data: items.map(i => i.count), backgroundColor: items.map(i => i.color), borderRadius: 6, maxBarThickness }],
  };
}

/** A ranked row per person / workspace / tag: completed, open (without the overdue ones) and overdue. */
export function stateRanked(
  rows: { id: string; label: string; sublabel?: string; total: number; open: number; completed: number; overdue: number }[],
): RankedItem[] {
  return rows.map(r => ({
    id: r.id,
    label: r.label,
    ...(r.sublabel ? { sublabel: r.sublabel } : {}),
    total: r.total,
    segments: [
      { value: r.completed, tone: 'good', label: 'Completed' },
      // "open" includes the overdue ones — show them separately
      { value: Math.max(0, r.open - r.overdue), tone: 'brand', label: 'Open' },
      { value: r.overdue, tone: 'bad', label: 'Overdue' },
    ],
  }));
}
