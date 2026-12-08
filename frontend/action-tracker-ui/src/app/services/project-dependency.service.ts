import { Injectable, inject, signal } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, tap } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import {
  CreateProjectDependency, DependencyCandidateList, ProjectDependency, ProjectDependencyList,
} from '../models/project-dependency.model';

/**
 * Cross-project dependencies (WO-2026-12 F-4). The list needs `Projects.View`; candidates, add and
 * delete need `Projects.Edit` and the right to manage the successor's project. 400 = the field
 * rules, a self-link, a General-milestone end, an end the caller cannot see; 403 = no right
 * (reason in `message`); 404 = the project cannot be seen, or the dependency is not one of its
 * live ones; 409 = a duplicate, a loop (the message names it) or a closed project.
 *
 * `latest` holds the last list loaded for a project: the Dependencies block loads it, the
 * project Gantt draws the links inside the project from it (one request per page load).
 */
@Injectable({ providedIn: 'root' })
export class ProjectDependencyService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/projects`;

  private readonly latestList = signal<ProjectDependencyList | null>(null);
  /** The last list loaded (by `list`), for any project — compare `projectId`. */
  readonly latest = this.latestList.asReadonly();

  private url(projectId: string, suffix = ''): string {
    return `${this.apiUrl}/${projectId}/dependencies${suffix}`;
  }

  /** Needs, needed by and inside — only dependencies whose both ends the caller sees. */
  list(projectId: string): Observable<ApiResponse<ProjectDependencyList>> {
    return this.http.get<ApiResponse<ProjectDependencyList>>(this.url(projectId))
      .pipe(tap(r => this.latestList.set(r?.data ?? null)));
  }

  /** Projects the Add form offers (at most 50; `hasMore` = type more). */
  candidates(projectId: string, search: string): Observable<ApiResponse<DependencyCandidateList>> {
    const s = search.trim();
    const params = s ? new HttpParams().set('search', s) : undefined;
    return this.http.get<ApiResponse<DependencyCandidateList>>(this.url(projectId, '/candidates'), { params });
  }

  /** The route's project is the successor. */
  create(projectId: string, body: CreateProjectDependency): Observable<ApiResponse<ProjectDependency>> {
    return this.http.post<ApiResponse<ProjectDependency>>(this.url(projectId), body);
  }

  delete(projectId: string, dependencyId: string): Observable<void> {
    return this.http.delete<void>(this.url(projectId, `/${dependencyId}`));
  }
}
