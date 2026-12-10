import { CanDeactivateFn } from '@angular/router';

/** The dashboard page (WO-2026-12 W-7): it asks itself whether the next address may be opened. */
export interface DashboardLeave {
  /** True = go on; false, or a promise resolving to false = stay. The page asks the user itself. */
  canLeave(url: string): boolean | Promise<boolean>;
}

/**
 * WO-2026-12 W-7: leaving a dashboard while the roadmap's scenario holds moves asks first — another dashboard or page drops
 * them (nothing is saved). The same dashboard at another address (a filter, the workspace, a tab naming it) goes on.
 * Typed by an interface so the route file does not load the page.
 */
export const dashboardLeaveGuard: CanDeactivateFn<DashboardLeave> = (page, _route, _state, next) =>
  page?.canLeave?.(next.url) ?? true;
