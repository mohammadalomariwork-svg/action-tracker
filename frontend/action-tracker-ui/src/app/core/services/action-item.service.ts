import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ActionItem, ActionItemCreate, ActionItemFilter, ActionItemMyStats, ActionItemUpdate, ActionStatus } from '../models/action-item.model';
import { ApiResponse, PagedResult } from '../models/api-response.model';

/**
 * The query of GET /api/action-items for a filter. Also the query of a dashboard
 * widget's drill-down route (WO-2026-11 D-2), which takes the same filter.
 */
export function actionItemFilterParams(filter: ActionItemFilter): HttpParams {
  let params = new HttpParams()
    .set('pageNumber', filter.pageNumber)
    .set('pageSize', filter.pageSize)
    .set('sortBy', filter.sortBy)
    .set('sortDescending', filter.sortDescending);

  if (filter.status != null) params = params.set('status', filter.status);
  if (filter.priority != null) params = params.set('priority', filter.priority);
  if (filter.assigneeId) params = params.set('assigneeId', filter.assigneeId);
  if (filter.workspaceId) params = params.set('workspaceId', filter.workspaceId);
  if (filter.projectId) params = params.set('projectId', filter.projectId);
  if (filter.milestoneId) params = params.set('milestoneId', filter.milestoneId);
  if (filter.isStandalone != null) params = params.set('isStandalone', filter.isStandalone);
  if (filter.searchTerm) params = params.set('searchTerm', filter.searchTerm);
  if (filter.includeDeleted) params = params.set('includeDeleted', true);
  if (filter.openOnly)            params = params.set('openOnly', true);
  if (filter.overdueOnly)         params = params.set('overdueOnly', true);
  if (filter.isEscalated != null) params = params.set('isEscalated', filter.isEscalated);
  if (filter.dueBucket)           params = params.set('dueBucket', filter.dueBucket);
  if (filter.ageBucket)           params = params.set('ageBucket', filter.ageBucket);
  if (filter.officeAgeBucket)     params = params.set('officeAgeBucket', filter.officeAgeBucket);   // WO-2026-12 W-1
  if (filter.actualEndFrom)       params = params.set('actualEndFrom', filter.actualEndFrom);       // WO-2026-12 W-4
  if (filter.actualEndTo)         params = params.set('actualEndTo', filter.actualEndTo);
  for (const id of filter.tagIds ?? []) params = params.append('tagIds', id);   // WO-2026-11 A-5
  if (filter.source != null)      params = params.set('source', filter.source);   // WO-2026-12 F-5
  if (filter.createdByOfficeOf)   params = params.set('createdByOfficeOf', filter.createdByOfficeOf);
  return params;
}

@Injectable({ providedIn: 'root' })
export class ActionItemService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/action-items`;

  getAll(filter: ActionItemFilter): Observable<ApiResponse<PagedResult<ActionItem>>> {
    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(this.apiUrl, { params: actionItemFilterParams(filter) });
  }

  getById(id: string): Observable<ApiResponse<ActionItem>> {
    return this.http.get<ApiResponse<ActionItem>>(`${this.apiUrl}/${id}`);
  }

  create(item: ActionItemCreate): Observable<ApiResponse<ActionItem>> {
    return this.http.post<ApiResponse<ActionItem>>(this.apiUrl, item);
  }

  update(id: string, item: ActionItemUpdate): Observable<ApiResponse<ActionItem>> {
    return this.http.put<ApiResponse<ActionItem>>(`${this.apiUrl}/${id}`, item);
  }

  delete(id: string): Observable<ApiResponse<void>> {
    return this.http.delete<ApiResponse<void>>(`${this.apiUrl}/${id}`);
  }

  restore(id: string): Observable<void> {
    return this.http.patch<void>(`${this.apiUrl}/${id}/restore`, {});
  }

  updateStatus(id: string, status: ActionStatus): Observable<ApiResponse<ActionItem>> {
    return this.http.patch<ApiResponse<ActionItem>>(`${this.apiUrl}/${id}/status`, { status });
  }

  processOverdue(): Observable<ApiResponse<number>> {
    return this.http.post<ApiResponse<number>>(`${this.apiUrl}/process-overdue`, {});
  }

  getMyStats(): Observable<ApiResponse<ActionItemMyStats>> {
    return this.http.get<ApiResponse<ActionItemMyStats>>(`${this.apiUrl}/my-stats`);
  }

  getMyActions(filter: Omit<ActionItemFilter, 'assigneeId'>): Observable<ApiResponse<PagedResult<ActionItem>>> {
    let params = new HttpParams()
      .set('pageNumber', filter.pageNumber)
      .set('pageSize', filter.pageSize)
      .set('sortBy', filter.sortBy)
      .set('sortDescending', filter.sortDescending);

    if (filter.status != null)   params = params.set('status', filter.status);
    if (filter.priority != null) params = params.set('priority', filter.priority);
    if (filter.searchTerm)       params = params.set('searchTerm', filter.searchTerm);
    if (filter.includeDeleted)   params = params.set('includeDeleted', true);
    if (filter.openOnly)            params = params.set('openOnly', true);
    if (filter.overdueOnly)         params = params.set('overdueOnly', true);
    if (filter.isEscalated != null) params = params.set('isEscalated', filter.isEscalated);
    if (filter.dueBucket)           params = params.set('dueBucket', filter.dueBucket);
    if (filter.ageBucket)           params = params.set('ageBucket', filter.ageBucket);
    for (const id of filter.tagIds ?? []) params = params.append('tagIds', id);   // WO-2026-11 A-5
    if (filter.source != null)      params = params.set('source', filter.source);   // WO-2026-12 F-5

    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(`${this.apiUrl}/my-actions`, { params });
  }

  getCreatedByMe(filter: Omit<ActionItemFilter, 'assigneeId'>): Observable<ApiResponse<PagedResult<ActionItem>>> {
    let params = new HttpParams()
      .set('pageNumber', filter.pageNumber)
      .set('pageSize', filter.pageSize)
      .set('sortBy', filter.sortBy)
      .set('sortDescending', filter.sortDescending);

    if (filter.status != null)   params = params.set('status', filter.status);
    if (filter.priority != null) params = params.set('priority', filter.priority);
    if (filter.searchTerm)       params = params.set('searchTerm', filter.searchTerm);
    if (filter.includeDeleted)   params = params.set('includeDeleted', true);

    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(`${this.apiUrl}/created-by-me`, { params });
  }

  /**
   * My Actions → "Assigned through a sub-item" (WO-2026-11 A-2): items where the
   * current user is assigned to a sub-item but not to the item itself. Kept out
   * of `getMyStats`, `getMyActions` and every dashboard count. Needs ActionItems.View.
   */
  getAssignedViaSubItems(filter: Pick<ActionItemFilter, 'pageNumber' | 'pageSize' | 'sortBy' | 'sortDescending'>):
    Observable<ApiResponse<PagedResult<ActionItem>>> {
    const params = new HttpParams()
      .set('pageNumber', filter.pageNumber)
      .set('pageSize', filter.pageSize)
      .set('sortBy', filter.sortBy)
      .set('sortDescending', filter.sortDescending);
    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(`${this.apiUrl}/assigned-via-sub-items`, { params });
  }

  /** Fetches every action item assigned to the current user (no pagination). */
  getAllMyActions(): Observable<ApiResponse<PagedResult<ActionItem>>> {
    const params = new HttpParams()
      .set('pageNumber', 1)
      .set('pageSize', 100)   // backend clamps at 100
      .set('sortBy', 'dueDate')
      .set('sortDescending', false);
    return this.http.get<ApiResponse<PagedResult<ActionItem>>>(`${this.apiUrl}/my-actions`, { params });
  }
}
