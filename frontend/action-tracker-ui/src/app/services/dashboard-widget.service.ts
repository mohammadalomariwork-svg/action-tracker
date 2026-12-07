import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';

import { environment } from '../../environments/environment';
import { ApiResponse, PagedResult } from '../core/models/api-response.model';
import { ActionItem, ActionItemFilter } from '../core/models/action-item.model';
import { actionItemFilterParams } from '../core/services/action-item.service';
import {
  ActionItemStatusCount, DashboardData, DashboardDataOptions, DashboardView, DrillKpiMeasures, DrillProjectMilestones,
  StaffMeasure, WidgetData, WidgetRef,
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
  getItems(ref: WidgetRef, filter: ActionItemFilter, mine: boolean, measure?: StaffMeasure): Observable<ApiResponse<PagedResult<ActionItem>>> {
    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/items`, { params: itemParams(filter, mine, measure) });
  }

  /**
   * WO-2026-11 D-5: the rows of {@link getItems} for the same filter counted per status, in status
   * order (statuses with none left out) — the group headers of a "by status" list.
   */
  getStatusCounts(ref: WidgetRef, filter: ActionItemFilter, mine: boolean, measure?: StaffMeasure): Observable<ActionItemStatusCount[]> {
    return this.http.get<ApiResponse<ActionItemStatusCount[]>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/items/status-counts`, { params: itemParams(filter, mine, measure) })
      .pipe(map(r => r.data ?? []));
  }

  /** WO-2026-11 D-5: a project row's milestones, each with the number of its items in the widget's list. Needs Milestones.View. */
  getProjectMilestones(ref: WidgetRef, projectId: string, workspaceId?: string): Observable<DrillProjectMilestones> {
    return this.http.get<ApiResponse<DrillProjectMilestones>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/projects/${projectId}/milestones`,
      { params: dataParams({ workspaceId }) })
      .pipe(map(r => r.data));
  }

  /** WO-2026-11 D-5: the targets and actuals a KPI row counted for `year`. */
  getKpiMeasures(ref: WidgetRef, kpiId: string, year?: number): Observable<DrillKpiMeasures> {
    return this.http.get<ApiResponse<DrillKpiMeasures>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/kpis/${kpiId}/measures`, { params: dataParams({ year }) })
      .pipe(map(r => r.data));
  }
}

function itemParams(filter: ActionItemFilter, mine: boolean, measure?: StaffMeasure): HttpParams {
  let params = actionItemFilterParams(filter);
  if (mine) params = params.set('mine', true);
  if (measure) params = params.set('measure', measure);
  return params;
}

function dataParams({ year, workspaceId }: DashboardDataOptions): HttpParams {
  let params = new HttpParams();
  if (year != null) params = params.set('year', year);
  if (workspaceId) params = params.set('workspaceId', workspaceId);
  return params;
}
