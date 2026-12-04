import { CanActivateFn, UrlMatchResult, UrlSegment } from '@angular/router';

import { requirePermission } from '../../../core/guards/permission-data.guard';

const GUID = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
/** The addresses of the old pages; each leads to the standard dashboard with that key. */
const OLD_PAGES = ['actions', 'projects', 'strategy'];

/**
 * Every dashboard address (WO-2026-11 D-3) as one route, so DashboardViewComponent stays
 * when the tab changes: `/dashboard`, `/dashboard/<id>` (param `id`) and the old
 * `/dashboard/actions|projects|strategy` (param `systemKey`).
 */
export function dashboardMatcher(segments: UrlSegment[]): UrlMatchResult | null {
  if (segments[0]?.path !== 'dashboard') return null;
  if (segments.length === 1) return { consumed: segments };
  if (segments.length > 2) return null;
  const last = segments[1];
  if (GUID.test(last.path)) return { consumed: segments, posParams: { id: last } };
  return OLD_PAGES.includes(last.path) ? { consumed: segments, posParams: { systemKey: last } } : null;
}

/** `/dashboard/strategy` keeps the permission its page had; without it the user goes to access-denied. */
export const strategyAddressGuard: CanActivateFn = route =>
  route.paramMap.get('systemKey') !== 'strategy' || requirePermission('StrategicPlans', 'View');
