import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import {
  DecisionOwnerOption, ProjectDecision, ProjectDecisionInput, ProjectDecisionList, ProjectDecisionStats,
} from '../models/project-decision.model';

/**
 * Project decisions (WO-2026-12 F-3). Reads and decide need `Projects.View`; raise, edit,
 * withdraw, delete, restore and the owner list need `Projects.Edit` and the right to manage
 * the project. 400 = the field rules, an owner who does not see the project, a milestone of
 * another project, a needed-by date that is not a working day; 403 = no right (reason in
 * `message`); 404 = the project cannot be seen or the decision is not one of its live ones;
 * 409 = decided / withdrawn (every role), or a closed project for raise / edit / delete / restore.
 */
@Injectable({ providedIn: 'root' })
export class ProjectDecisionService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/projects`;

  private url(projectId: string, suffix = ''): string {
    return `${this.apiUrl}/${projectId}/decisions${suffix}`;
  }

  /** The project's live decisions, or with `deleted` the deleted ones (managers only). */
  list(projectId: string, deleted = false): Observable<ApiResponse<ProjectDecisionList>> {
    const params = deleted ? new HttpParams().set('deleted', 'true') : undefined;
    return this.http.get<ApiResponse<ProjectDecisionList>>(this.url(projectId), { params });
  }

  stats(projectId: string): Observable<ApiResponse<ProjectDecisionStats>> {
    return this.http.get<ApiResponse<ProjectDecisionStats>>(this.url(projectId, '/stats'));
  }

  ownerCandidates(projectId: string): Observable<ApiResponse<DecisionOwnerOption[]>> {
    return this.http.get<ApiResponse<DecisionOwnerOption[]>>(this.url(projectId, '/owner-candidates'));
  }

  create(projectId: string, body: ProjectDecisionInput): Observable<ApiResponse<ProjectDecision>> {
    return this.http.post<ApiResponse<ProjectDecision>>(this.url(projectId), body);
  }

  /** Every field replaced. */
  update(projectId: string, decisionId: string, body: ProjectDecisionInput): Observable<ApiResponse<ProjectDecision>> {
    return this.http.put<ApiResponse<ProjectDecision>>(this.url(projectId, `/${decisionId}`), body);
  }

  withdraw(projectId: string, decisionId: string): Observable<ApiResponse<ProjectDecision>> {
    return this.http.post<ApiResponse<ProjectDecision>>(this.url(projectId, `/${decisionId}/withdraw`), {});
  }

  decide(projectId: string, decisionId: string, decisionText: string): Observable<ApiResponse<ProjectDecision>> {
    return this.http.post<ApiResponse<ProjectDecision>>(this.url(projectId, `/${decisionId}/decide`), { decisionText });
  }

  delete(projectId: string, decisionId: string): Observable<void> {
    return this.http.delete<void>(this.url(projectId, `/${decisionId}`));
  }

  restore(projectId: string, decisionId: string): Observable<ApiResponse<ProjectDecision>> {
    return this.http.patch<ApiResponse<ProjectDecision>>(this.url(projectId, `/${decisionId}/restore`), {});
  }

  /** My pending decisions as decision owner, over the projects I see (My Approvals → Decisions). */
  mine(): Observable<ApiResponse<ProjectDecision[]>> {
    return this.http.get<ApiResponse<ProjectDecision[]>>(`${environment.apiBaseUrl}/decisions/mine`);
  }
}
