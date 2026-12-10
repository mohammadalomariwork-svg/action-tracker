import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import { EmailLinkDetail, EmailLinkEntityType } from '../models/email-link.model';

/**
 * WO-2026-13 O-6 (AM-3): the e-mails a record was created from through the Outlook add-in — `GET /api/email-links`
 * (`EmailLinksController`). Needs the record type's View permission (`ActionItems.View` / `Projects.View`, 403
 * otherwise) and a record the caller sees (404 otherwise — hidden, deleted and unknown alike). No add-in permission.
 */
@Injectable({ providedIn: 'root' })
export class EmailLinkService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/email-links`;

  /** The record's e-mail links, newest first (usually none or one). */
  forRecord(entityType: EmailLinkEntityType, entityId: string): Observable<EmailLinkDetail[]> {
    const params = new HttpParams().set('entityType', entityType).set('entityId', entityId);
    return this.http.get<ApiResponse<EmailLinkDetail[]>>(this.apiUrl, { params }).pipe(map(res => res.data ?? []));
  }
}
