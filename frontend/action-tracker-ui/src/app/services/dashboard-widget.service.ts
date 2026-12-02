import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';

import { environment } from '../../environments/environment';
import { ApiResponse, PagedResult } from '../core/models/api-response.model';
import { ActionItem, ActionItemFilter } from '../core/models/action-item.model';
import { actionItemFilterParams } from '../core/services/action-item.service';
import { DashboardData, WidgetData, WidgetRef } from '../models/dashboard-widget.model';

/**
 * The widget data routes of a stored dashboard (WO-2026-11 D-2, DashboardsController).
 * All need Dashboard.View; a dashboard or widget not shown to the caller is 404, a
 * widget whose permission the caller lacks is 403 with the reason. The scope is set by
 * the server from the dashboard's links — nothing sent here can widen it.
 */
@Injectable({ providedIn: 'root' })
export class DashboardWidgetService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/dashboards`;

  /** Every widget shown to the caller, each source computed once. `year`: the strategy widgets' year (default: this year). */
  getDashboardData(dashboardId: string, year?: number): Observable<DashboardData> {
    return this.http.get<ApiResponse<DashboardData>>(`${this.apiUrl}/${dashboardId}/data`, { params: yearParams(year) })
      .pipe(map(r => r.data));
  }

  /** One widget's data. */
  getWidgetData(ref: WidgetRef, year?: number): Observable<WidgetData> {
    return this.http.get<ApiResponse<WidgetData>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/data`, { params: yearParams(year) })
      .pipe(map(r => r.data));
  }

  /**
   * The action items behind a widget's figure: the filter of GET /api/action-items
   * (`mine` = the caller's own, as /my-actions) under the widget's scope.
   */
  getItems(ref: WidgetRef, filter: ActionItemFilter, mine: boolean): Observable<ApiResponse<PagedResult<ActionItem>>> {
    let params = actionItemFilterParams(filter);
    if (mine) params = params.set('mine', true);
    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/items`, { params });
  }
}

function yearParams(year: number | undefined): HttpParams {
  return year == null ? new HttpParams() : new HttpParams().set('year', year);
}
