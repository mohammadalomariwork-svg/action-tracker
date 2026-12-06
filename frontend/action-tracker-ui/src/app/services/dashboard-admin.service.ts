import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';

import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import {
  DashboardDetail, DashboardPreview, DashboardPreviewRequest, DashboardSummary, SaveDashboardDefinition,
  UserGroupDetail, UserGroupSummary, WidgetCatalogItem,
} from '../models/dashboard-admin.model';
import { DashboardDataOptions } from '../models/dashboard-widget.model';

/**
 * Dashboards Management (WO-2026-11 D-4) over the D-1 admin API. Every route needs a DashboardManagement
 * permission (View on reads and the preview; Create, Edit, Delete or Assign on writes — a refused one is 403).
 * The builder saves through `saveDefinition`, one transaction: all of it or nothing.
 */
@Injectable({ providedIn: 'root' })
export class DashboardAdminService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/admin/dashboards`;

  list(includeDeleted = false): Observable<DashboardSummary[]> {
    return this.http.get<ApiResponse<DashboardSummary[]>>(this.url, { params: { includeDeleted } }).pipe(map(r => r.data ?? []));
  }

  get(id: string): Observable<DashboardDetail> {
    return this.http.get<ApiResponse<DashboardDetail>>(`${this.url}/${id}`).pipe(map(r => r.data));
  }

  /** A new, empty, unassigned dashboard (Create). */
  create(name: string, description: string | null): Observable<DashboardDetail> {
    return this.http.post<ApiResponse<DashboardDetail>>(this.url, { name, description, isActive: true }).pipe(map(r => r.data));
  }

  /** Switches the dashboard on or off at once (Edit; 409 on a system dashboard). */
  setActive(id: string, isActive: boolean): Observable<DashboardDetail> {
    return this.http.put<ApiResponse<DashboardDetail>>(`${this.url}/${id}/active`, { isActive }).pipe(map(r => r.data));
  }

  /** Soft delete (Delete; 409 on a system dashboard). */
  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.url}/${id}`);
  }

  /** Restore (Edit; 409 when a live dashboard has taken its name). */
  restore(id: string): Observable<DashboardDetail> {
    return this.http.patch<ApiResponse<DashboardDetail>>(`${this.url}/${id}/restore`, {}).pipe(map(r => r.data));
  }

  /** A non-system copy with the widgets, audiences and every link; not the assignments (Create). */
  clone(id: string): Observable<DashboardDetail> {
    return this.http.post<ApiResponse<DashboardDetail>>(`${this.url}/${id}/clone`, {}).pipe(map(r => r.data));
  }

  /** The builder's save — one transaction; 409 when `version` is no longer the stored one. */
  saveDefinition(id: string, body: SaveDashboardDefinition): Observable<DashboardDetail> {
    return this.http.put<ApiResponse<DashboardDetail>>(`${this.url}/${id}/definition`, body).pipe(map(r => r.data));
  }

  /** The draft drawn with the caller's own figures; `as` makes only the layout someone else's. */
  preview(body: DashboardPreviewRequest, options: DashboardDataOptions = {}): Observable<DashboardPreview> {
    let params = new HttpParams();
    if (options.year != null) params = params.set('year', options.year);
    if (options.workspaceId) params = params.set('workspaceId', options.workspaceId);
    return this.http.post<ApiResponse<DashboardPreview>>(`${this.url}/preview`, body, { params }).pipe(map(r => r.data));
  }

  /** The palette (DashboardManagement.View). */
  catalog(): Observable<WidgetCatalogItem[]> {
    return this.http.get<ApiResponse<WidgetCatalogItem[]>>(`${environment.apiBaseUrl}/dashboards/widget-catalog`).pipe(map(r => r.data ?? []));
  }
}

/** User groups (WO-2026-11 D-1, Q1): named lists of users used as targets. Each call saves at once. */
@Injectable({ providedIn: 'root' })
export class UserGroupService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/admin/user-groups`;

  list(includeDeleted = false): Observable<UserGroupSummary[]> {
    return this.http.get<ApiResponse<UserGroupSummary[]>>(this.url, { params: { includeDeleted } }).pipe(map(r => r.data ?? []));
  }

  get(id: string): Observable<UserGroupDetail> {
    return this.http.get<ApiResponse<UserGroupDetail>>(`${this.url}/${id}`).pipe(map(r => r.data));
  }

  create(name: string, description: string | null): Observable<UserGroupDetail> {
    return this.http.post<ApiResponse<UserGroupDetail>>(this.url, { name, description }).pipe(map(r => r.data));
  }

  update(id: string, name: string, description: string | null): Observable<UserGroupDetail> {
    return this.http.put<ApiResponse<UserGroupDetail>>(`${this.url}/${id}`, { name, description }).pipe(map(r => r.data));
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.url}/${id}`);
  }

  restore(id: string): Observable<UserGroupDetail> {
    return this.http.patch<ApiResponse<UserGroupDetail>>(`${this.url}/${id}/restore`, {}).pipe(map(r => r.data));
  }

  addMembers(id: string, userIds: string[]): Observable<UserGroupDetail> {
    return this.http.post<ApiResponse<UserGroupDetail>>(`${this.url}/${id}/members`, { userIds }).pipe(map(r => r.data));
  }

  removeMember(id: string, userId: string): Observable<UserGroupDetail> {
    return this.http.delete<ApiResponse<UserGroupDetail>>(`${this.url}/${id}/members/${encodeURIComponent(userId)}`).pipe(map(r => r.data));
  }
}
