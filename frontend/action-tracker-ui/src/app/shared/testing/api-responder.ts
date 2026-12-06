import { HttpRequest, HttpResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { EnvironmentProviders, Provider } from '@angular/core';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';

import { ToastService } from '../../core/services/toast.service';
import { PermissionStateService } from '../../features/permissions/services/permission-state.service';

const EMPTY_PAGE = { items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0, hasNextPage: false, hasPreviousPage: false };

/** For every other request: an empty list that is an empty page as well. */
const NOTHING = Object.assign([], EMPTY_PAGE);

/** A list page as the API wraps it. */
export const apiPage = (items: readonly unknown[]) => ({ ...EMPTY_PAGE, items, totalCount: items.length, totalPages: 1 });

/**
 * Renders a whole screen in a spec: every request is answered at once with
 * `{ success: true, data }` — `data` of the first route its URL ends with, else nothing —
 * and every permission is granted, or only those in `granted` ("Area.Action").
 * Use the fixtures of `api-fixtures.ts` as `data`.
 */
export function provideApi(routes: Record<string, unknown>, params: Record<string, string> = {}, granted?: readonly string[]):
    { requests: HttpRequest<unknown>[]; providers: (Provider | EnvironmentProviders)[] } {
  const requests: HttpRequest<unknown>[] = [];
  const map = convertToParamMap(params);
  return {
    requests,
    providers: [
      provideRouter([]),
      provideHttpClient(withInterceptors([req => {
        requests.push(req);
        const hit = Object.keys(routes).find(r => req.url.endsWith(r));
        return of(new HttpResponse({ status: 200, body: { success: true, data: hit ? routes[hit] : NOTHING } }));
      }])),
      { provide: ActivatedRoute, useValue: {
        snapshot: { paramMap: map, queryParamMap: convertToParamMap({}), data: {} },
        paramMap: of(map), queryParamMap: of(convertToParamMap({})), queryParams: of({}), params: of(params), data: of({}),
      } },
      { provide: PermissionStateService, useValue: {
        permissions$: new BehaviorSubject<unknown[]>([]),
        hasPermission: (area: string, action: string) => !granted || granted.includes(`${area}.${action}`),
      } },
      { provide: ToastService, useValue: { success: () => {}, error: () => {}, warning: () => {}, info: () => {} } },
    ],
  };
}

/** The text of every element a selector finds. */
export const texts = (host: HTMLElement, selector: string) =>
  [...host.querySelectorAll(selector)].map(e => e.textContent!.replace(/\s+/g, ' ').trim());
