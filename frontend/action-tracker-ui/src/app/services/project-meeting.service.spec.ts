import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { ProjectMeetingService } from './project-meeting.service';
import { environment } from '../../environments/environment';

// WO-2026-14 MM-4: the meeting routes of MM-2 and the status route of MM-1.
describe('ProjectMeetingService (WO-2026-14 MM-4)', () => {
  let service: ProjectMeetingService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/projects/P/meetings`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ProjectMeetingService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('reads the status, the list and one meeting; retries and removes', () => {
    service.featureStatus().subscribe();
    http.expectOne({ method: 'GET', url: `${environment.apiBaseUrl}/document-ai/status` }).flush({ success: true });
    service.list('P').subscribe();
    http.expectOne({ method: 'GET', url: base }).flush({ success: true });
    service.get('P', 'M').subscribe();
    http.expectOne({ method: 'GET', url: `${base}/M` }).flush({ success: true });
    service.retry('P', 'M').subscribe();
    const retry = http.expectOne({ method: 'POST', url: `${base}/M/retry` });
    expect(retry.request.body).toEqual({});
    retry.flush({ success: true });
    service.delete('P', 'M').subscribe();
    http.expectOne({ method: 'DELETE', url: `${base}/M` }).flush(null);
  });

  it('uploads multipart: the file under its name, a title only when given, confirmDuplicate only when confirmed', () => {
    const file = new File(['%PDF-1.7'], 'minutes 15.pdf', { type: 'application/pdf' });
    service.upload('P', file, null).subscribe();
    let req = http.expectOne({ method: 'POST', url: base });
    let form = req.request.body as FormData;
    expect([...form.keys()]).toEqual(['file']);
    expect((form.get('file') as File).name).toBe('minutes 15.pdf');
    expect((form.get('file') as File).type).toBe('application/pdf');
    req.flush({ success: true });

    service.upload('P', file, 'Steering committee 15', true).subscribe();
    req = http.expectOne({ method: 'POST', url: base });
    form = req.request.body as FormData;
    expect([...form.keys()]).toEqual(['file', 'title', 'confirmDuplicate']);
    expect(form.get('title')).toBe('Steering committee 15');
    expect(form.get('confirmDuplicate')).toBe('true');
    req.flush({ success: true });
  });

  it('gives an untyped .docx its type (the server refuses application/octet-stream)', () => {
    const file = new File(['PK'], 'minutes.docx', { type: '' });
    service.upload('P', file, null).subscribe();
    const req = http.expectOne({ method: 'POST', url: base });
    const sent = (req.request.body as FormData).get('file') as File;
    expect(sent.type).toBe('application/vnd.openxmlformats-officedocument.wordprocessingml.document');
    expect(sent.name).toBe('minutes.docx');
    req.flush({ success: true });
  });
});
