import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, catchError, map, of, shareReplay } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import { ProjectOrgUnitOption } from '../models/project-org-unit-option.model';

/**
 * The org units a project's "Owning org unit" can be (WO-2026-12 F-6, AM-1): `GET /api/projects/org-unit-options`
 * (`Projects.View`) — every live org unit, depth-first. One request, kept for five minutes; never errors: a failed
 * load gives `null`, so a form still shows the project's current unit (it comes with the project) and says the list
 * could not be loaded.
 */
@Injectable({ providedIn: 'root' })
export class ProjectOrgUnitService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/projects/org-unit-options`;
  private static readonly CacheMs = 5 * 60 * 1000;
  private cache: { at: number; list$: Observable<ProjectOrgUnitOption[] | null> } | null = null;

  options(): Observable<ProjectOrgUnitOption[] | null> {
    if (this.cache && Date.now() - this.cache.at < ProjectOrgUnitService.CacheMs) return this.cache.list$;
    const list$ = this.http.get<ApiResponse<ProjectOrgUnitOption[]>>(this.url).pipe(
      map(res => res.data ?? []),
      catchError(() => {
        this.cache = null;
        return of(null);
      }),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
    this.cache = { at: Date.now(), list$ };
    return list$;
  }
}
