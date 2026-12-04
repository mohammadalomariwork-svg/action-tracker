import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, UrlSegment, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';

import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { dashboardMatcher, strategyAddressGuard } from './dashboard.matcher';

describe('dashboardMatcher (WO-2026-11 D-3)', () => {
  const match = (url: string): Record<string, unknown> | null => {
    const result = dashboardMatcher(url.split('/').map(p => new UrlSegment(p, {})));
    return result && { consumed: result.consumed.length,
      ...Object.fromEntries(Object.entries(result.posParams ?? {}).map(([k, v]) => [k, v.path])) };
  };
  const ID = 'D3000000-0000-4000-8001-00000000000a';

  it('takes /dashboard, /dashboard/<id> and the addresses of the old pages', () => {
    expect(match('dashboard')).toEqual({ consumed: 1 });
    expect(match(`dashboard/${ID}`)).toEqual({ consumed: 2, id: ID });
    expect(match('dashboard/actions')).toEqual({ consumed: 2, systemKey: 'actions' });
    expect(match('dashboard/projects')).toEqual({ consumed: 2, systemKey: 'projects' });
    expect(match('dashboard/strategy')).toEqual({ consumed: 2, systemKey: 'strategy' });
  });

  it('leaves everything else to the other routes', () => {
    for (const url of ['dashboard/overview', 'dashboard/123', `dashboard/${ID}/edit`, 'management', 'projects', '']) {
      expect(match(url)).withContext(url).toBeNull();
    }
  });
});

describe('strategyAddressGuard', () => {
  const run = async (systemKey: string | null, granted: boolean) => {
    const perms = { permissions$: of([{}]), hasPermission: (a: string, b: string) => granted && a === 'StrategicPlans' && b === 'View' };
    TestBed.resetTestingModule().configureTestingModule({ providers: [provideRouter([{ path: '**', children: [] }]), { provide: PermissionStateService, useValue: perms }] });
    const route = { paramMap: convertToParamMap(systemKey ? { systemKey } : {}) } as ActivatedRouteSnapshot;
    return await TestBed.runInInjectionContext(() => strategyAddressGuard(route, {} as RouterStateSnapshot));
  };

  it('keeps StrategicPlans.View on /dashboard/strategy, and asks nothing of the other addresses', async () => {
    expect(await run('strategy', true)).toBeTrue();
    expect(await run('strategy', false)).toBeFalse();
    expect(await run('actions', false)).toBeTrue();
    expect(await run(null, false)).toBeTrue();
  });
});
