import { DashboardView, SystemDashboardKey } from '../../../models/dashboard-widget.model';

const SYSTEM_ICON: Readonly<Record<SystemDashboardKey, string>> = {
  overview: 'bi bi-speedometer2',
  actions:  'bi bi-check2-square',
  projects: 'bi bi-kanban',
  strategy: 'bi bi-bullseye',
  staff:    'bi bi-person-check',   // WO-2026-11 D-5
  // WO-2026-12 W-6: the executive dashboards
  'exec-overview':   'bi bi-briefcase',
  'exec-department': 'bi bi-diagram-3',
  'exec-project':    'bi bi-clipboard-data',
  'exec-actions':    'bi bi-list-check',
  'exec-roadmap':    'bi bi-calendar-range',
};

const GENERAL_ICON = 'bi bi-grid-1x2';

/**
 * A dashboard's icon in the tab bar and its header; one of an administrator's own takes the general one — and so does
 * a system dashboard this client does not know yet (a newer server), rather than no icon.
 */
export function dashboardIcon(dashboard: Pick<DashboardView, 'systemKey'>): string {
  return (dashboard.systemKey && SYSTEM_ICON[dashboard.systemKey]) || GENERAL_ICON;
}
