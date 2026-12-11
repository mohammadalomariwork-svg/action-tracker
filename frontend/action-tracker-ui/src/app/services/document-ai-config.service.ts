import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from '../core/models/api-response.model';
import { DocumentAiConfig, DocumentAiTestResult, UpdateDocumentAiConfig } from '../models/document-ai.model';

/**
 * AI document parsing settings (WO-2026-14 MM-1 API, MM-4 page). `GET` needs `DocumentAi.View`; `PUT` and the
 * connection test `DocumentAi.Edit`. 400 = a field's rule (FluentValidation, keyed by field); 422 = a key this
 * server cannot protect, or the feature switched on while it cannot work; 409 = two first saves at once.
 *
 * The API key travels only in the body of `save` — never in an address — and nothing here logs a body.
 */
@Injectable({ providedIn: 'root' })
export class DocumentAiConfigService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/document-ai-config`;

  get(): Observable<ApiResponse<DocumentAiConfig>> {
    return this.http.get<ApiResponse<DocumentAiConfig>>(this.apiUrl);
  }

  /** Only the fields present change; a blank or missing `apiKey` keeps the saved key. */
  save(body: UpdateDocumentAiConfig): Observable<ApiResponse<DocumentAiConfig>> {
    return this.http.put<ApiResponse<DocumentAiConfig>>(this.apiUrl, body);
  }

  /** GetServerTime, then GetCapabilities with the saved key — no document is sent. Uses the saved settings. */
  test(): Observable<ApiResponse<DocumentAiTestResult>> {
    return this.http.post<ApiResponse<DocumentAiTestResult>>(`${this.apiUrl}/test`, {});
  }
}
