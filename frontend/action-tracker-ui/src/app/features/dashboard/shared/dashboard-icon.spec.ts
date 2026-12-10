import { DashboardView, SystemDashboardKey } from '../../../models/dashboard-widget.model';
import { dashboardIcon } from './dashboard-icon';

/** WO-2026-12 W-6: every system dashboard has its own icon; anything else takes the general one. */
describe('dashboardIcon', () => {
  const keys: SystemDashboardKey[] = [
    'overview', 'actions', 'projects', 'strategy', 'staff',
    'exec-overview', 'exec-department', 'exec-project', 'exec-actions', 'exec-roadmap',
  ];

  it('gives each system dashboard an icon of its own', () => {
    const icons = keys.map(systemKey => dashboardIcon({ systemKey }));
    icons.forEach(icon => expect(icon).toMatch(/^bi bi-[a-z0-9-]+$/));
    expect(new Set(icons).size).toBe(keys.length);
    expect(icons).not.toContain('bi bi-grid-1x2');
  });

  it("gives an administrator's own dashboard and an unknown system key the general icon", () => {
    expect(dashboardIcon({ systemKey: null })).toBe('bi bi-grid-1x2');
    expect(dashboardIcon({})).toBe('bi bi-grid-1x2');
    const newer = { systemKey: 'exec-scenario' } as unknown as Pick<DashboardView, 'systemKey'>;
    expect(dashboardIcon(newer)).toBe('bi bi-grid-1x2');
  });
});
