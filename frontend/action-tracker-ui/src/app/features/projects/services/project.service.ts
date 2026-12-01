import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import {
  ProjectResponse,
  ProjectCreate,
  ProjectUpdate,
  ProjectFilter,
  ProjectStats,
  ProjectDateConflicts,
  ProjectScheduleChanges,
  StrategicObjectiveOption,
} from '../models/project.models';
import { ApiResponse, PagedResult } from '../../../core/models/api-response.model';

@Injectable({ providedIn: 'root' })
export class ProjectService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/projects`;

  getAll(filter: ProjectFilter): Observable<ApiResponse<PagedResult<ProjectResponse>>> {
    let params = new HttpParams()
      .set('pageNumber', filter.pageNumber)
      .set('pageSize', filter.pageSize)
      .set('sortBy', filter.sortBy)
      .set('sortDescending', filter.sortDescending);

    if (filter.workspaceId) params = params.set('workspaceId', filter.workspaceId);
    if (filter.status) params = params.set('status', filter.status);
    if (filter.projectType) params = params.set('projectType', filter.projectType);
    if (filter.priority) params = params.set('priority', filter.priority);
    if (filter.internalClassificationId) params = params.set('internalClassificationId', filter.internalClassificationId);
    if (filter.unclassified) params = params.set('unclassified', true);
    if (filter.searchTerm) params = params.set('searchTerm', filter.searchTerm);
    if (filter.mine) params = params.set('mine', true);
    if (filter.includeDeleted) params = params.set('includeDeleted', filter.includeDeleted);
    if (filter.strategicObjectiveIds?.length) {
      for (const id of filter.strategicObjectiveIds) {
        params = params.append('strategicObjectiveIds', id);
      }
    }

    return this.http.get<ApiResponse<PagedResult<ProjectResponse>>>(this.apiUrl, { params });
  }

  getById(id: string): Observable<ApiResponse<ProjectResponse>> {
    return this.http.get<ApiResponse<ProjectResponse>>(`${this.apiUrl}/${id}`);
  }

  create(data: ProjectCreate): Observable<ApiResponse<ProjectResponse>> {
    return this.http.post<ApiResponse<ProjectResponse>>(this.apiUrl, data);
  }

  update(id: string, data: ProjectUpdate): Observable<ApiResponse<ProjectResponse>> {
    return this.http.put<ApiResponse<ProjectResponse>>(`${this.apiUrl}/${id}`, data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/${id}`);
  }

  restore(id: string): Observable<void> {
    return this.http.patch<void>(`${this.apiUrl}/${id}/restore`, {});
  }

  getStats(projectId: string): Observable<ApiResponse<ProjectStats>> {
    return this.http.get<ApiResponse<ProjectStats>>(`${this.apiUrl}/${projectId}/stats`);
  }

  /** WO-2026-11 P-4 (rule 6): existing records whose planned dates do not nest — read-only. */
  getDateConflicts(projectId: string): Observable<ApiResponse<ProjectDateConflicts>> {
    return this.http.get<ApiResponse<ProjectDateConflicts>>(`${this.apiUrl}/${projectId}/date-conflicts`);
  }

  /** WO-2026-11 P-4b (rule 6): every planned-date change after the project's baseline, newest first. */
  getScheduleChanges(projectId: string): Observable<ApiResponse<ProjectScheduleChanges>> {
    return this.http.get<ApiResponse<ProjectScheduleChanges>>(`${this.apiUrl}/${projectId}/schedule-changes`);
  }

  getStrategicObjectivesForWorkspace(workspaceId: string): Observable<ApiResponse<StrategicObjectiveOption[]>> {
    return this.http.get<ApiResponse<StrategicObjectiveOption[]>>(
      `${this.apiUrl}/strategic-objectives-for-workspace/${workspaceId}`
    );
  }

}
