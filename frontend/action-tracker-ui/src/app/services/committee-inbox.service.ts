import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { EMPTY, Observable, expand, map, reduce, takeWhile } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import { AssignableUser } from '../core/models/action-item.model';
import {
  CommitteeInboxConvert, CommitteeInboxConvertResult, CommitteeInboxCount, CommitteeInboxPage, CommitteeOrigin,
  ProjectTargetMilestones, ProjectTargetPage, WorkspaceTarget,
} from '../models/committee-inbox.model';

/** Whether a row is still open, with the inbox's total as the look-up found it. */
export interface InboxRowState {
  open: boolean;
  totalCount: number;
  available: boolean;
}

/** The page size the server allows at most (`CommitteeInboxRules.MaxPageSize`); used only to look a row up again. */
const SCAN_PAGE_SIZE = 50;

/**
 * WO-2026-15 CM-2 — the committee inbox routes of CM-1 (`CommitteeInboxController`). Every inbox route needs
 * `ActionItems.Create` (403 otherwise — call them only for a holder); `committee-origin` needs `ActionItems.View`.
 *
 * **The places come only from the inbox's own target routes** (`/api/committee-inbox/targets/…`): the places where the
 * caller may create an action item **and** is in the assignee pool (Q3) — never the workspace or project lists.
 */
@Injectable({ providedIn: 'root' })
export class CommitteeInboxService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/committee-inbox`;

  /** How many open committee actions the caller has — the only request My Actions makes when there are none. */
  count(): Observable<CommitteeInboxCount> {
    return this.http.get<ApiResponse<CommitteeInboxCount>>(`${this.base}/count`).pipe(map(res => res.data));
  }

  /** One page of the caller's open rows, newest first (server default 20, at most 50). */
  list(page = 1, pageSize?: number): Observable<CommitteeInboxPage> {
    let params = new HttpParams().set('page', page);
    if (pageSize) params = params.set('pageSize', pageSize);
    return this.http.get<ApiResponse<CommitteeInboxPage>>(this.base, { params }).pipe(map(res => res.data));
  }

  /**
   * Whether a row is still open for the caller — read from the list itself (the server is the only judge), page by
   * page until it is found. Used after a 404 / 409 of convert, which answers both "the row is not open any more" and a
   * refusal of the create (a place that is not a target, a closed project).
   */
  isOpen(inboxId: number): Observable<InboxRowState> {
    return this.list(1, SCAN_PAGE_SIZE).pipe(
      expand(p => p.items.some(i => i.inboxId === inboxId) || p.page * p.pageSize >= p.totalCount || !p.items.length
        ? EMPTY
        : this.list(p.page + 1, SCAN_PAGE_SIZE)),
      takeWhile(p => !p.items.some(i => i.inboxId === inboxId), true),
      reduce<CommitteeInboxPage, InboxRowState>((acc, p) => ({
        open: acc.open || p.items.some(i => i.inboxId === inboxId),
        totalCount: p.totalCount,
        available: p.available,
      }), { open: false, totalCount: 0, available: true }),
    );
  }

  /** The active workspaces where the caller may create a standalone action item and be assigned. */
  workspaceTargets(): Observable<WorkspaceTarget[]> {
    return this.http.get<ApiResponse<WorkspaceTarget[]>>(`${this.base}/targets/workspaces`).pipe(map(res => res.data ?? []));
  }

  /** The projects the caller may add an action item to and be assigned in, by code or name. */
  projectTargets(search: string, page = 1): Observable<ProjectTargetPage> {
    let params = new HttpParams().set('page', page);
    if (search) params = params.set('search', search);
    return this.http.get<ApiResponse<ProjectTargetPage>>(`${this.base}/targets/projects`, { params }).pipe(map(res => res.data));
  }

  /** A project target's live milestones with their planned windows (404 for any other project). */
  milestones(projectId: string): Observable<ProjectTargetMilestones> {
    return this.http.get<ApiResponse<ProjectTargetMilestones>>(
      `${this.base}/targets/projects/${encodeURIComponent(projectId)}/milestones`).pipe(map(res => res.data));
  }

  /** The assignee pool of one place, as the web forms offer it; the caller is in it. */
  assignees(place: { workspaceId: string } | { projectId: string }): Observable<AssignableUser[]> {
    const params = 'workspaceId' in place
      ? new HttpParams().set('workspaceId', place.workspaceId)
      : new HttpParams().set('projectId', place.projectId);
    return this.http.get<ApiResponse<AssignableUser[]>>(`${this.base}/targets/assignees`, { params })
      .pipe(map(res => res.data ?? []));
  }

  /** Create action: 201 with the new item; the row is marked read in the same transaction. */
  convert(inboxId: number, body: CommitteeInboxConvert): Observable<CommitteeInboxConvertResult> {
    return this.http.post<ApiResponse<CommitteeInboxConvertResult>>(`${this.base}/${inboxId}/convert`, body)
      .pipe(map(res => res.data));
  }

  /** Dismiss with an optional reason (at most 200 characters, one line). 204. */
  dismiss(inboxId: number, reason: string): Observable<void> {
    const trimmed = reason.trim();
    return this.http.post<void>(`${this.base}/${inboxId}/dismiss`, trimmed ? { reason: trimmed } : {});
  }

  /** The committee an action item was converted from; 404 for every other item. */
  origin(actionItemId: string): Observable<CommitteeOrigin> {
    return this.http.get<ApiResponse<CommitteeOrigin>>(
      `${environment.apiBaseUrl}/action-items/${encodeURIComponent(actionItemId)}/committee-origin`).pipe(map(res => res.data));
  }
}
