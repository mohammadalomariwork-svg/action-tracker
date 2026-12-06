import { HttpErrorResponse, HttpRequest, HttpResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { Component, EnvironmentProviders, Provider, input, output } from '@angular/core';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, Observable, of, throwError } from 'rxjs';

import { AuthService } from '../../../../core/services/auth.service';
import { ToastService } from '../../../../core/services/toast.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { D4Fixtures, d4 } from './dashboard-admin-fixtures';

/** What a route answers: a body (wrapped as `{ success, data }`) or an error status with a reason. */
export type FakeAnswer = { data: unknown } | { status: number; message?: string };

export interface FakeApi {
  fixtures: D4Fixtures;
  requests: HttpRequest<unknown>[];
  /** Overrides by "METHOD path-suffix" (first match wins), checked before the defaults. */
  answers: Map<string, (req: HttpRequest<unknown>) => FakeAnswer>;
  providers: (Provider | EnvironmentProviders)[];
}

/**
 * The Dashboards Management API for specs (WO-2026-11 D-4): the generated fixtures for every read, and whatever a spec
 * sets in `answers` for the writes. `granted` = the "Area.Action" permissions the user holds.
 */
export function fakeDashboardsApi(granted: readonly string[], params: Record<string, string> = { id: 'd4d4d4d4-1111-4222-8333-444444444444' }): FakeApi {
  const fixtures = d4();
  const requests: HttpRequest<unknown>[] = [];
  const answers = new Map<string, (req: HttpRequest<unknown>) => FakeAnswer>();
  const defaults: [string, (req: HttpRequest<unknown>) => FakeAnswer][] = [
    ['GET /dashboards/widget-catalog', () => ({ data: fixtures.catalog })],
    ['GET /admin/dashboards/' + fixtures.systemDetail.id, () => ({ data: fixtures.systemDetail })],
    ['GET /admin/dashboards/' + fixtures.detail.id, () => ({ data: fixtures.detail })],
    ['GET /admin/dashboards', () => ({ data: fixtures.summaries })],
    ['GET /admin/user-groups', () => ({ data: fixtures.groups })],
    ['GET /roles', () => ({ data: [
      { id: 'role-team-member', name: 'Team Member', userCount: 1672, permissionCount: 9 },
      { id: 'role-admin', name: 'Admin', userCount: 13, permissionCount: 120 },
    ] })],
    ['GET /workspaces', () => ({ data: [
      { id: 'aaaaaaaa-1111-4222-8333-444444444444', title: 'Digital Services', organizationUnit: 'DS', isActive: true, isPrivate: false },
      { id: 'aaaaaaab-1111-4222-8333-444444444444', title: 'Facilities', organizationUnit: 'FM', isActive: true, isPrivate: false },
      { id: 'aaaaaaac-1111-4222-8333-444444444444', title: 'Research', organizationUnit: 'RS', isActive: true, isPrivate: false },
    ] })],
    // As the server answers: the person's layout only when one was asked for.
    ['POST /admin/dashboards/preview', req => {
      const asked = (req.body as { as?: unknown } | null)?.as;
      if (asked) return { data: fixtures.preview };
      const { as: _as, getsThisDashboard: _g, notShownReason: _n, ...rest } = fixtures.preview;
      return { data: { ...rest, tabs: [], widgets: fixtures.preview.widgets.map(w => w.hiddenReason === 'audience' || w.hiddenReason === 'permission'
        ? { ...w, shown: true, hiddenReason: undefined, requiredPermission: undefined, dataShown: true, data: null } : w) } };
    }],
  ];
  const find = (req: HttpRequest<unknown>) => {
    const path = req.url.split('?')[0];
    for (const [key, fn] of [...answers, ...defaults]) {
      const [method, suffix] = key.split(' ');
      if (method === req.method && path.endsWith(suffix)) return fn(req);
    }
    return { data: [] } as FakeAnswer;
  };
  return {
    fixtures, requests, answers,
    providers: [
      provideRouter([]),
      provideHttpClient(withInterceptors([req => {
        requests.push(req);
        const answer = find(req);
        if ('status' in answer) {
          return throwError(() => new HttpErrorResponse({
            status: answer.status, url: req.url,
            error: answer.status === 0 ? new ProgressEvent('error') : { success: false, message: answer.message ?? null, data: null },
          }));
        }
        return of(new HttpResponse({ status: 200, body: { success: true, data: answer.data } }));
      }])),
      { provide: ActivatedRoute, useValue: {
        snapshot: { paramMap: convertToParamMap(params), queryParamMap: convertToParamMap({}), data: {} },
        paramMap: of(convertToParamMap(params)), queryParamMap: of(convertToParamMap({})), queryParams: of({}), params: of(params), data: of({}),
      } },
      { provide: PermissionStateService, useValue: {
        permissions$: new BehaviorSubject<unknown[]>([]),
        hasPermission: (area: string, action: string) => granted.includes(`${area}.${action}`),
      } },
      { provide: ToastService, useValue: { success: () => {}, error: () => {}, warning: () => {}, info: () => {} } },
      { provide: AuthService, useValue: { currentUser$: of({ displayName: 'Admin Person' } as unknown) as Observable<unknown> } },
    ],
  };
}

/** The shared confirm dialog without Bootstrap's script: `open()` is recorded, the spec answers with `confirmed`. */
@Component({ selector: 'app-confirm-dialog', standalone: true, template: '<p class="stub-confirm">{{ message() }}</p>' })
export class ConfirmDialogStub {
  readonly title = input('');
  readonly message = input('');
  readonly confirmLabel = input('');
  readonly cancelLabel = input('');
  readonly danger = input(false);
  readonly confirmed = output<boolean>();
  opened = 0;
  open(): void { this.opened++; }
  close(): void { /* nothing */ }
}

export const ALL_DM = ['View', 'Create', 'Edit', 'Delete', 'Assign'].map(a => `DashboardManagement.${a}`);
export const LOOKUPS = ['Roles.View', 'UserManagement.View'];
