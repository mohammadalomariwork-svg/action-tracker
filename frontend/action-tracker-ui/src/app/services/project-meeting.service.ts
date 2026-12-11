import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import { DocumentAiStatus } from '../models/document-ai.model';
import { ProjectMeetingDetail, ProjectMeetingList } from '../models/project-meeting.model';
import { meetingUploadFile } from '../shared/utils/project-meeting-rules.util';

/**
 * The meetings of a project (WO-2026-14 MM-2 API, MM-4 screen).
 *
 * Reads need `Projects.View` and a project the caller sees (404 otherwise). Import and retry need
 * `Projects.Edit`, the manage right and a project that accepts items; retry only for the uploader
 * of a failed import; remove `Projects.Edit` and the manage right. Import and retry answer 202 at
 * once — the minutes are read in the background. 400 = the file; 403 = no right (reason in
 * `message`); 409 = closed project, an import already running, the same file imported before
 * (`data` = who and when — send `confirmDuplicate`), a retry of an import that did not fail;
 * 429 = the hourly limit (`Retry-After`); 503 = AI document parsing is off or not set up.
 */
@Injectable({ providedIn: 'root' })
export class ProjectMeetingService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/projects`;

  private url(projectId: string, suffix = ''): string {
    return `${this.apiUrl}/${projectId}/meetings${suffix}`;
  }

  /** `GET /api/document-ai/status` — any signed-in user: whether importing minutes is offered now. */
  featureStatus(): Observable<ApiResponse<DocumentAiStatus>> {
    return this.http.get<ApiResponse<DocumentAiStatus>>(`${environment.apiBaseUrl}/document-ai/status`);
  }

  list(projectId: string): Observable<ApiResponse<ProjectMeetingList>> {
    return this.http.get<ApiResponse<ProjectMeetingList>>(this.url(projectId));
  }

  get(projectId: string, meetingId: string): Observable<ApiResponse<ProjectMeetingDetail>> {
    return this.http.get<ApiResponse<ProjectMeetingDetail>>(this.url(projectId, `/${meetingId}`));
  }

  /** `multipart/form-data`: the file, the optional title, and `confirmDuplicate` only when the caller confirmed. */
  upload(projectId: string, file: File, title: string | null, confirmDuplicate = false): Observable<ApiResponse<ProjectMeetingDetail>> {
    const form = new FormData();
    form.append('file', meetingUploadFile(file), file.name);
    if (title) form.append('title', title);
    if (confirmDuplicate) form.append('confirmDuplicate', 'true');
    return this.http.post<ApiResponse<ProjectMeetingDetail>>(this.url(projectId), form);
  }

  retry(projectId: string, meetingId: string): Observable<ApiResponse<ProjectMeetingDetail>> {
    return this.http.post<ApiResponse<ProjectMeetingDetail>>(this.url(projectId, `/${meetingId}/retry`), {});
  }

  delete(projectId: string, meetingId: string): Observable<void> {
    return this.http.delete<void>(this.url(projectId, `/${meetingId}`));
  }
}
