import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import { DocumentAiStatus } from '../models/document-ai.model';
import {
  ActionItemMeeting, MeetingConvertResult, MeetingReview, MeetingReviewActionUpdate, MeetingReviewMeetingUpdate,
  ProjectMeetingDetail, ProjectMeetingList,
} from '../models/project-meeting.model';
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
 *
 * MM-5 (the MM-3 API): the review and its writes need `Projects.Edit` and the manage right (a
 * reader gets 403; a meeting not read yet 409); every write answers the whole review. Convert also
 * needs `ActionItems.Create` and answers 200 with one result per row — a refused row carries the
 * web create route's status and reason. Nothing here talks to the ConverterAPI.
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

  // ── MM-5: review and convert ───────────────────────────────────────────────────────────────────

  review(projectId: string, meetingId: string): Observable<ApiResponse<MeetingReview>> {
    return this.http.get<ApiResponse<MeetingReview>>(this.url(projectId, `/${meetingId}/review`));
  }

  updateMeeting(projectId: string, meetingId: string, body: MeetingReviewMeetingUpdate): Observable<ApiResponse<MeetingReview>> {
    return this.http.put<ApiResponse<MeetingReview>>(this.url(projectId, `/${meetingId}`), body);
  }

  updateAction(projectId: string, meetingId: string, actionId: string, body: MeetingReviewActionUpdate): Observable<ApiResponse<MeetingReview>> {
    return this.http.put<ApiResponse<MeetingReview>>(this.url(projectId, `/${meetingId}/actions/${actionId}`), body);
  }

  skip(projectId: string, meetingId: string, actionId: string): Observable<ApiResponse<MeetingReview>> {
    return this.http.patch<ApiResponse<MeetingReview>>(this.url(projectId, `/${meetingId}/actions/${actionId}/skip`), {});
  }

  unskip(projectId: string, meetingId: string, actionId: string): Observable<ApiResponse<MeetingReview>> {
    return this.http.patch<ApiResponse<MeetingReview>>(this.url(projectId, `/${meetingId}/actions/${actionId}/unskip`), {});
  }

  complete(projectId: string, meetingId: string): Observable<ApiResponse<MeetingReview>> {
    return this.http.post<ApiResponse<MeetingReview>>(this.url(projectId, `/${meetingId}/complete`), {});
  }

  reopen(projectId: string, meetingId: string): Observable<ApiResponse<MeetingReview>> {
    return this.http.post<ApiResponse<MeetingReview>>(this.url(projectId, `/${meetingId}/reopen`), {});
  }

  /** Creates the chosen rows' action items as the caller — only rows the reviewer ticked and confirmed. */
  convert(projectId: string, meetingId: string, actionIds: readonly string[]): Observable<ApiResponse<MeetingConvertResult>> {
    return this.http.post<ApiResponse<MeetingConvertResult>>(this.url(projectId, `/${meetingId}/convert`), { actionIds: [...actionIds] });
  }

  /** `GET /api/action-items/{id}/meeting` (`ActionItems.View`) — one 404 for every item without a meeting the caller sees. */
  itemMeeting(actionItemId: string): Observable<ApiResponse<ActionItemMeeting>> {
    return this.http.get<ApiResponse<ActionItemMeeting>>(`${environment.apiBaseUrl}/action-items/${actionItemId}/meeting`);
  }
}
