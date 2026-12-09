import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { ApiResponse } from '../../../core/models/api-response.model';
import { EmailLinkRecord, OutlookAddinContext } from '../models/outlook-addin.models';

/** WO-2026-13 O-3 / O-4: the pane's calls to `/api/outlook-addin` (O-1). Every route needs `OutlookAddin.Use`. */
@Injectable({ providedIn: 'root' })
export class OutlookAddinApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/outlook-addin`;

  /** Who is signed in, which of the three paths the pane may offer, and the upload rules. 403 without the permission. */
  context(): Observable<OutlookAddinContext> {
    return this.http.get<ApiResponse<OutlookAddinContext>>(`${this.baseUrl}/context`).pipe(map(res => res.data));
  }

  /**
   * O-4: the records created from this e-mail that the caller may see, newest first. The message id is the only part
   * of the e-mail the pane sends before Create.
   */
  links(internetMessageId: string): Observable<EmailLinkRecord[]> {
    const params = new HttpParams().set('internetMessageId', internetMessageId);
    return this.http
      .get<ApiResponse<EmailLinkRecord[]>>(`${this.baseUrl}/links`, { params })
      .pipe(map(res => res.data ?? []));
  }
}
