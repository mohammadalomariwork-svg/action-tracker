import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';

import { environment } from '../../environments/environment';
import { ApiResponse, PagedResult } from '../core/models/api-response.model';
import { ActionItem, ActionItemFilter } from '../core/models/action-item.model';
import { actionItemFilterParams } from '../core/services/action-item.service';
import {
  DashboardData, DashboardDataOptions, DashboardView, WidgetData, WidgetRef,
} from '../models/dashboard-widget.model';

/**
 * The dashboards assigned to the caller and their data (WO-2026-11 D-2 / D-3, DashboardsController).
 * All need Dashboard.View; a dashboard or widget not shown to the caller is 404, a
 * widget whose permission the caller lacks is 403 with the reason. The scope is set by
 * the server from the dashboard's links — a chosen workspace can only narrow it.
 */
@Injectable({ providedIn: 'root' })
export class DashboardWidgetService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/dashboards`;

  /** Every dashboard assigned to the caller in order, with the widgets shown to them. */
  getMine(): Observable<DashboardView[]> {
    return this.http.get<ApiResponse<DashboardView[]>>(`${this.apiUrl}/mine`).pipe(map(r => r.data ?? []));
  }

  /** Every widget shown to the caller, each source computed once. */
  getDashboardData(dashboardId: string, options: DashboardDataOptions = {}): Observable<DashboardData> {
    return this.http.get<ApiResponse<DashboardData>>(`${this.apiUrl}/${dashboardId}/data`, { params: dataParams(options) })
      .pipe(map(r => r.data));
  }

  /** One widget's data. */
  getWidgetData(ref: WidgetRef, options: DashboardDataOptions = {}): Observable<WidgetData> {
    return this.http.get<ApiResponse<WidgetData>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/data`, { params: dataParams(options) })
      .pipe(map(r => r.data));
  }

  /**
   * The action items behind a widget's figure: the filter of GET /api/action-items
   * (`mine` = the caller's own, as /my-actions) under the widget's scope; the filter's
   * `workspaceId` narrows it as `options.workspaceId` narrows the data.
   */
  getItems(ref: WidgetRef, filter: ActionItemFilter, mine: boolean): Observable<ApiResponse<PagedResult<ActionItem>>> {
    let params = actionItemFilterParams(filter);
    if (mine) params = params.set('mine', true);
    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/items`, { params });
  }
}

function dataParams({ year, workspaceId }: DashboardDataOptions): HttpParams {
  let params = new HttpParams();
  if (year != null) params = params.set('year', year);
  if (workspaceId) params = params.set('workspaceId', workspaceId);
  return params;
}
