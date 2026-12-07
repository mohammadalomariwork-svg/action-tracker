import { DashboardView, SystemDashboardKey } from '../../../models/dashboard-widget.model';

const SYSTEM_ICON: Readonly<Record<SystemDashboardKey, string>> = {
  overview: 'bi bi-speedometer2',
  actions:  'bi bi-check2-square',
  projects: 'bi bi-kanban',
  strategy: 'bi bi-bullseye',
  staff:    'bi bi-person-check',   // WO-2026-11 D-5
};

/** A dashboard's icon in the tab bar and its header; one of an administrator's own takes the general one. */
export function dashboardIcon(dashboard: Pick<DashboardView, 'systemKey'>): string {
  return dashboard.systemKey ? SYSTEM_ICON[dashboard.systemKey] : 'bi bi-grid-1x2';
}
