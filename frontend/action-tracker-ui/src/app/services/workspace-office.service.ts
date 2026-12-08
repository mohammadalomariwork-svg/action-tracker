import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import {
  SetWorkspaceHealthThresholds, WorkspaceHealthThresholds, WorkspaceOfficeStaff,
} from '../models/workspace-office.model';

/**
 * Office settings of a workspace (WO-2026-12 F-6) — `WorkspaceOfficeSettingsController`. Reads need
 * `Workspaces.View` and a workspace the caller sees at workspace level (404 otherwise); writes need
 * `Workspaces.Edit` and are for the workspace's admins and the Admin role (403 with the reason for others).
 * The reason of a refusal is the response's `message`.
 */
@Injectable({ providedIn: 'root' })
export class WorkspaceOfficeService {
  private readonly http = inject(HttpClient);
  private readonly base = environment.apiBaseUrl;

  private url(workspaceId: string, rest: string): string {
    return `${this.base}/workspaces/${workspaceId}/${rest}`;
  }

  /** The workspace's own thresholds (null = the system defaults), the defaults and the pair in use. */
  getHealthThresholds(workspaceId: string): Observable<ApiResponse<WorkspaceHealthThresholds>> {
    return this.http.get<ApiResponse<WorkspaceHealthThresholds>>(this.url(workspaceId, 'health-thresholds'));
  }

  /** Both thresholds, or both null to use the system defaults. 400 with the reason otherwise. */
  setHealthThresholds(workspaceId: string, body: SetWorkspaceHealthThresholds): Observable<ApiResponse<WorkspaceHealthThresholds>> {
    return this.http.put<ApiResponse<WorkspaceHealthThresholds>>(this.url(workspaceId, 'health-thresholds'), body);
  }

  /** The office staff list by name. */
  getOfficeStaff(workspaceId: string): Observable<ApiResponse<WorkspaceOfficeStaff[]>> {
    return this.http.get<ApiResponse<WorkspaceOfficeStaff[]>>(this.url(workspaceId, 'office-staff'));
  }

  /** Adds an active admin or member of the workspace (400 otherwise, 409 when already listed). Notifies nobody. */
  addOfficeStaff(workspaceId: string, userId: string): Observable<ApiResponse<WorkspaceOfficeStaff>> {
    return this.http.post<ApiResponse<WorkspaceOfficeStaff>>(this.url(workspaceId, 'office-staff'), { userId });
  }

  /** Removes a person from the list (404 when they are not on it). */
  removeOfficeStaff(workspaceId: string, userId: string): Observable<void> {
    return this.http.delete<void>(this.url(workspaceId, `office-staff/${encodeURIComponent(userId)}`));
  }
}
