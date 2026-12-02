import { DashboardRiskRow } from '../../../../models/dashboard-widget.model';
import { DrillRow, DrillTone } from '../../shared/drilldown.model';
import { BRAND, TONE } from '../../shared/chart-theme';

// Shared by the risk widgets (WO-2026-11 D-2). Ratings are RiskRating values:
// 0 Critical, 1 High, 2 Medium, 3 Low.

export const RISK_RATING_COLOR: Record<string, string> = {
  '0': TONE.bad, '1': TONE.warn, '2': BRAND.blue, '3': TONE.neutral,
};

export function ratingTone(rating: number): DrillTone {
  switch (rating) {
    case 0:  return 'bad';
    case 1:  return 'warn';
    case 2:  return 'brand';
    default: return 'neutral';
  }
}

const day = (iso: string) => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });

/** Drill-down row for a risk; it leads to the risk's page. */
export function riskDrillRow(r: DashboardRiskRow): DrillRow {
  return {
    code: r.code,
    title: r.title,
    subtitle: [`${r.projectCode} · ${r.projectName}`, r.statusLabel, r.ownerName && `Owner ${r.ownerName}`].filter(Boolean).join(' · '),
    badge: `${r.ratingLabel} · ${r.score}`,
    badgeTone: ratingTone(r.rating),
    meta: r.dueDate ? (r.isOverdue ? `Overdue since ${day(r.dueDate)}` : `Due ${day(r.dueDate)}`) : 'No due date',
    metaTone: r.isOverdue ? 'bad' : 'neutral',
    link: ['/projects', r.projectId, 'risks', r.id],
  };
}
