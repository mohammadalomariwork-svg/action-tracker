import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { ApiResponse } from '../../../core/models/api-response.model';
import { ActionItemCreate } from '../../../core/models/action-item.model';
import { ProjectCreate } from '../../projects/models/project.models';
import {
  AssigneeTargets,
  EmailActionItemResult,
  EmailLinkRecord,
  EmailMessagePayload,
  EmailProjectResult,
  OutlookAddinContext,
  ProjectTargetMilestones,
  ProjectTargetPage,
  WorkspaceTarget,
  WorkspaceTargetFor,
} from '../models/outlook-addin.models';
import { OfficeHostService } from './office-host.service';

/** Where an action item would go: a workspace (standalone) or a project. */
export type AssigneePlace = { workspaceId: string } | { projectId: string };

/**
 * The web app's create body with the e-mail beside its fields — the `payload` part of a conversion (O-2). Since O-6
 * the service adds `client`, the Office platform, for the server's log line ({@link OfficeHostService.platform}).
 */
export type ActionItemConversion = ActionItemCreate & { email: EmailMessagePayload };
export type ProjectConversion = ProjectCreate & { email: EmailMessagePayload };

/** WO-2026-13 O-3 / O-4 / O-5: the pane's calls to `/api/outlook-addin` (O-1, O-2). Every route needs `OutlookAddin.Use`. */
@Injectable({ providedIn: 'root' })
export class OutlookAddinApiService {
  private readonly http = inject(HttpClient);
  private readonly host = inject(OfficeHostService);
  private readonly baseUrl = `${environment.apiUrl}/outlook-addin`;

  /** Who is signed in, which of the three paths the pane may offer, and the upload rules. 403 without the permission. */
  context(): Observable<OutlookAddinContext> {
    return this.http.get<ApiResponse<OutlookAddinContext>>(`${this.baseUrl}/context`).pipe(map(res => res.data));
  }

  /**
   * O-4: the records created from this e-mail that the caller may see, newest first. The message id is the only part
   * of the e-mail the pane sends before Create — since O-6 (owner decision 1) in the request body of a POST, never in
   * the address, so it stays out of the server's and any proxy's request logs.
   */
  links(internetMessageId: string): Observable<EmailLinkRecord[]> {
    return this.http
      .post<ApiResponse<EmailLinkRecord[]>>(`${this.baseUrl}/links`, { internetMessageId })
      .pipe(map(res => res.data ?? []));
  }

  /** O-5: the active workspaces where the create would be accepted for the caller. */
  workspaceTargets(kind: WorkspaceTargetFor): Observable<WorkspaceTarget[]> {
    const params = new HttpParams().set('for', kind);
    return this.http
      .get<ApiResponse<WorkspaceTarget[]>>(`${this.baseUrl}/targets/workspaces`, { params })
      .pipe(map(res => res.data ?? []));
  }

  /** O-5: one page of the projects the caller may add an action item to today, searched by code or name. */
  projectTargets(search: string, page = 1): Observable<ProjectTargetPage> {
    let params = new HttpParams().set('page', page);
    if (search.trim()) params = params.set('search', search.trim());
    return this.http
      .get<ApiResponse<ProjectTargetPage>>(`${this.baseUrl}/targets/projects`, { params })
      .pipe(map(res => res.data));
  }

  /** O-5: the live milestones of a project target with their planned windows. 404 when it is not a target. */
  milestones(projectId: string): Observable<ProjectTargetMilestones> {
    return this.http
      .get<ApiResponse<ProjectTargetMilestones>>(`${this.baseUrl}/targets/projects/${encodeURIComponent(projectId)}/milestones`)
      .pipe(map(res => res.data));
  }

  /**
   * O-5: the assignee pool of a place — the list the web forms use — and which of `emails` (the e-mail's sender and
   * recipients, at most 50) are in it. The addresses are the only other part of the e-mail sent before Create — since
   * O-6-02 in the request body of a POST with the place, never in the address (like `links`).
   */
  assignees(place: AssigneePlace, emails: readonly string[]): Observable<AssigneeTargets> {
    const body = 'workspaceId' in place
      ? { workspaceId: place.workspaceId, emails: [...emails] }
      : { projectId: place.projectId, emails: [...emails] };
    return this.http
      .post<ApiResponse<AssigneeTargets>>(`${this.baseUrl}/targets/assignees`, body)
      .pipe(map(res => res.data ?? { pool: [], addresses: [] }));
  }

  /** O-5: creates an action item from the e-mail — the web create body + `email` as the part `payload`, the ticked files. */
  convertActionItem(payload: ActionItemConversion, files: readonly File[]): Observable<EmailActionItemResult> {
    return this.http
      .post<ApiResponse<EmailActionItemResult>>(`${this.baseUrl}/action-items`, conversionForm(this.withClient(payload), files))
      .pipe(map(res => res.data));
  }

  /** O-5: creates a Draft project from the e-mail. A project takes no files (AM-3), so none are sent. */
  convertProject(payload: ProjectConversion): Observable<EmailProjectResult> {
    return this.http
      .post<ApiResponse<EmailProjectResult>>(`${this.baseUrl}/projects`, conversionForm(this.withClient(payload), []))
      .pipe(map(res => res.data));
  }

  /** O-6: the payload with `client` = the Office platform, when Office reported one. */
  private withClient<T extends object>(payload: T): T & { client?: string } {
    const client = this.host.platform();
    return client ? { ...payload, client } : payload;
  }
}

/** `multipart/form-data`: the JSON part `payload`, then one part `files` per file (the browser sets the boundary). */
export function conversionForm(payload: object, files: readonly File[]): FormData {
  const form = new FormData();
  form.append('payload', JSON.stringify(payload));
  for (const file of files) form.append('files', file, file.name);
  return form;
}
