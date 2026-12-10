import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';

import { environment } from '../../environments/environment';
import { ApiResponse, PagedResult } from '../core/models/api-response.model';
import { ActionItem, ActionItemFilter } from '../core/models/action-item.model';
import { actionItemFilterParams } from '../core/services/action-item.service';
import {
  ActionItemStatusCount, DashboardContextValues, DashboardData, DashboardDataOptions, DashboardView, DrillKpiMeasures,
  DrillProjectMilestones, ItemsMeasure, WidgetData, WidgetRef,
} from '../models/dashboard-widget.model';
import { RoadmapScenarioAnswer, RoadmapScenarioMove } from '../models/roadmap-widget.model';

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

  /**
   * WO-2026-15 DB-3: saves the caller's own order of a dashboard's widgets and answers the dashboard in it. Ids that
   * are not widgets shown to the caller are ignored by the server; widgets left out follow in the standard order.
   */
  saveMyLayout(dashboardId: string, widgetIds: readonly string[]): Observable<DashboardView> {
    return this.http.put<ApiResponse<DashboardView>>(`${this.apiUrl}/${dashboardId}/my-layout`, { widgetIds }).pipe(map(r => r.data));
  }

  /** WO-2026-15 DB-3: "Reset to the standard order" — removes the caller's own order and answers the dashboard. */
  resetMyLayout(dashboardId: string): Observable<DashboardView> {
    return this.http.delete<ApiResponse<DashboardView>>(`${this.apiUrl}/${dashboardId}/my-layout`).pipe(map(r => r.data));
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
   * WO-2026-12 W-7: the roadmap widgets of the dashboard worked out as if the moves were made — `ref` is the
   * `roadmap.gantt` widget, the options are the page's (workspace and context). Nothing is saved and no live plan
   * changes; the server answers it `no-store`.
   */
  runScenario(ref: WidgetRef, moves: readonly RoadmapScenarioMove[], options: DashboardDataOptions = {}): Observable<RoadmapScenarioAnswer> {
    return this.http.post<ApiResponse<RoadmapScenarioAnswer>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/scenario`, { moves }, { params: dataParams({ ...options, year: undefined }) })
      .pipe(map(r => r.data));
  }

  /**
   * The action items behind a widget's figure: the filter of GET /api/action-items
   * (`mine` = the caller's own, as /my-actions) under the widget's scope; the filter's
   * `workspaceId` narrows it as `options.workspaceId` narrows the data. WO-2026-12 F-8: `context` = the dashboard's
   * department, type, RAG and period — a portfolio widget's list is narrowed as its figure is; every other widget
   * ignores them.
   */
  getItems(ref: WidgetRef, filter: ActionItemFilter, mine: boolean, measure?: ItemsMeasure, context: DashboardContextValues = {})
    : Observable<ApiResponse<PagedResult<ActionItem>>> {
    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/items`, { params: itemParams(filter, mine, measure, context) });
  }

  /**
   * WO-2026-11 D-5: the rows of {@link getItems} for the same filter counted per status, in status
   * order (statuses with none left out) — the group headers of a "by status" list.
   */
  getStatusCounts(ref: WidgetRef, filter: ActionItemFilter, mine: boolean, measure?: ItemsMeasure, context: DashboardContextValues = {})
    : Observable<ActionItemStatusCount[]> {
    return this.http.get<ApiResponse<ActionItemStatusCount[]>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/items/status-counts`, { params: itemParams(filter, mine, measure, context) })
      .pipe(map(r => r.data ?? []));
  }

  /** WO-2026-11 D-5: a project row's milestones, each with the number of its items in the widget's list. Needs Milestones.View. */
  getProjectMilestones(ref: WidgetRef, projectId: string, workspaceId?: string): Observable<DrillProjectMilestones> {
    return this.http.get<ApiResponse<DrillProjectMilestones>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/projects/${projectId}/milestones`,
      { params: dataParams({ workspaceId }) })
      .pipe(map(r => r.data));
  }

  /**
   * WO-2026-11 D-5: the targets and actuals a KPI row counted for `year`. WO-2026-15 DB-2: `workspaceId` narrows the
   * KPIs as it narrows the data (the plans linked to the chosen workspace), so the level lists what the row counted.
   */
  getKpiMeasures(ref: WidgetRef, kpiId: string, year?: number, workspaceId?: string): Observable<DrillKpiMeasures> {
    return this.http.get<ApiResponse<DrillKpiMeasures>>(
      `${this.apiUrl}/${ref.dashboardId}/widgets/${ref.widgetId}/kpis/${kpiId}/measures`, { params: dataParams({ year, workspaceId }) })
      .pipe(map(r => r.data));
  }
}

function itemParams(filter: ActionItemFilter, mine: boolean, measure: ItemsMeasure | undefined, context: DashboardContextValues): HttpParams {
  let params = actionItemFilterParams(filter);
  if (mine) params = params.set('mine', true);
  if (measure) params = params.set('measure', measure);
  return contextParams(params, context);
}

function dataParams({ year, workspaceId, projectId, ...context }: DashboardDataOptions): HttpParams {
  let params = new HttpParams();
  if (year != null) params = params.set('year', year);
  if (workspaceId) params = params.set('workspaceId', workspaceId);
  if (projectId) params = params.set('projectId', projectId);
  return contextParams(params, context);
}

/** WO-2026-12 F-8: the context values that are set, under the API's names. */
function contextParams(params: HttpParams, { departmentId, projectType, rag, period }: DashboardContextValues): HttpParams {
  if (departmentId) params = params.set('departmentId', departmentId);
  if (projectType) params = params.set('projectType', projectType);
  if (rag) params = params.set('rag', rag);
  if (period) params = params.set('period', period);
  return params;
}
