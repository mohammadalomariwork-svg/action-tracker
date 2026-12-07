import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import {
  ProjectStatusUpdate, ProjectStatusUpdateCreate, ProjectStatusUpdateInput, ProjectStatusUpdateLatest,
  ProjectStatusUpdateList, ProjectStatusUpdateState,
} from '../models/project-status-update.model';

/**
 * Project status updates (WO-2026-12 F-2). Reads and the request need `Projects.View`,
 * writes `Projects.Edit` and the manage right. 400 = the field rules or a report date after
 * today, 403 = no right (reason in `message`), 404 = the project cannot be seen or the
 * update is not visible (someone else's draft), 409 = submitted (cannot change), a second
 * draft, a request within 24 hours (naming the time), a project that is not Active / On
 * Hold, nobody to ask.
 */
@Injectable({ providedIn: 'root' })
export class ProjectStatusUpdateService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/projects`;

  private url(projectId: string, suffix = ''): string {
    return `${this.apiUrl}/${projectId}/status-updates${suffix}`;
  }

  list(projectId: string): Observable<ApiResponse<ProjectStatusUpdateList>> {
    return this.http.get<ApiResponse<ProjectStatusUpdateList>>(this.url(projectId));
  }

  latest(projectId: string): Observable<ApiResponse<ProjectStatusUpdateLatest>> {
    return this.http.get<ApiResponse<ProjectStatusUpdateLatest>>(this.url(projectId, '/latest'));
  }

  create(projectId: string, body: ProjectStatusUpdateCreate): Observable<ApiResponse<ProjectStatusUpdate>> {
    return this.http.post<ApiResponse<ProjectStatusUpdate>>(this.url(projectId), body);
  }

  /** Edits the caller's own draft (every field replaced). */
  update(projectId: string, updateId: string, body: ProjectStatusUpdateInput): Observable<ApiResponse<ProjectStatusUpdate>> {
    return this.http.put<ApiResponse<ProjectStatusUpdate>>(this.url(projectId, `/${updateId}`), body);
  }

  /** Submits the caller's own draft. One-way. */
  submit(projectId: string, updateId: string): Observable<ApiResponse<ProjectStatusUpdate>> {
    return this.http.post<ApiResponse<ProjectStatusUpdate>>(this.url(projectId, `/${updateId}/submit`), {});
  }

  /** Deletes the caller's own draft. */
  delete(projectId: string, updateId: string): Observable<void> {
    return this.http.delete<void>(this.url(projectId, `/${updateId}`));
  }

  /** Asks the project's managers for a status update; answers the project's state. */
  request(projectId: string): Observable<ApiResponse<ProjectStatusUpdateState>> {
    return this.http.post<ApiResponse<ProjectStatusUpdateState>>(this.url(projectId, '/request'), {});
  }
}
