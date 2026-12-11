import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { DocumentAiConfigService } from './document-ai-config.service';
import { environment } from '../../environments/environment';

// WO-2026-14 MM-4: the settings routes of MM-1; the key only ever in the PUT's body.
describe('DocumentAiConfigService (WO-2026-14 MM-4)', () => {
  let service: DocumentAiConfigService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/document-ai-config`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(DocumentAiConfigService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('reads, saves and tests on /document-ai-config', () => {
    service.get().subscribe();
    http.expectOne({ method: 'GET', url: base }).flush({ success: true });
    service.test().subscribe();
    const test = http.expectOne({ method: 'POST', url: `${base}/test` });
    expect(test.request.body).toEqual({});
    test.flush({ success: true });
  });

  it('sends the key in the body of the PUT only — never in the address', () => {
    service.save({ apiKey: 'K-123', maxWaitMinutes: 45 }).subscribe();
    const put = http.expectOne(r => r.method === 'PUT');
    expect(put.request.urlWithParams).toBe(base);
    expect(put.request.urlWithParams).not.toContain('K-123');
    expect(put.request.params.keys()).toEqual([]);
    expect(put.request.body).toEqual({ apiKey: 'K-123', maxWaitMinutes: 45 });
    put.flush({ success: true });
  });
});
