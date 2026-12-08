import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import { PlanningPeriod, PlanningPeriodInput, ProjectPlanningPeriod } from '../models/planning-period.model';

/**
 * Planning periods (WO-2026-12 F-4). `/api/planning-periods`: list and get `Calendars.View`,
 * create `Calendars.Create`, update and restore `Calendars.Edit`, delete `Calendars.Delete`.
 * `GET /api/projects/{id}/planning-periods`: the periods that apply to one project (its
 * workspace's calendar), `Projects.View`, 404 for a project the caller cannot see.
 * A window (`from` / `to`, `yyyy-MM-dd`) may cover at most 3,660 days.
 */
@Injectable({ providedIn: 'root' })
export class PlanningPeriodService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/planning-periods`;

  /** Every period (also inactive ones); with `includeDeleted` the deleted ones too. No window = all. */
  getAll(options: { from?: string; to?: string; includeDeleted?: boolean } = {}): Observable<ApiResponse<PlanningPeriod[]>> {
    let params = new HttpParams();
    if (options.from) params = params.set('from', options.from);
    if (options.to) params = params.set('to', options.to);
    if (options.includeDeleted) params = params.set('includeDeleted', 'true');
    return this.http.get<ApiResponse<PlanningPeriod[]>>(this.apiUrl, { params });
  }

  create(body: PlanningPeriodInput): Observable<ApiResponse<PlanningPeriod>> {
    return this.http.post<ApiResponse<PlanningPeriod>>(this.apiUrl, body);
  }

  /** Every field replaced. */
  update(id: string, body: PlanningPeriodInput): Observable<ApiResponse<PlanningPeriod>> {
    return this.http.put<ApiResponse<PlanningPeriod>>(`${this.apiUrl}/${id}`, body);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/${id}`);
  }

  restore(id: string): Observable<ApiResponse<PlanningPeriod>> {
    return this.http.patch<ApiResponse<PlanningPeriod>>(`${this.apiUrl}/${id}/restore`, {});
  }

  /** The periods that apply to the project, within the window (default: the project calendar route's). */
  forProject(projectId: string, window: { from?: string; to?: string } = {}): Observable<ApiResponse<ProjectPlanningPeriod[]>> {
    let params = new HttpParams();
    if (window.from) params = params.set('from', window.from);
    if (window.to) params = params.set('to', window.to);
    return this.http.get<ApiResponse<ProjectPlanningPeriod[]>>(
      `${environment.apiBaseUrl}/projects/${projectId}/planning-periods`, { params });
  }
}
