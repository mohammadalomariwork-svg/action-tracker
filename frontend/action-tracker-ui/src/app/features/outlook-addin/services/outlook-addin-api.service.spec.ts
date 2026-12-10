import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { OfficeHostService } from './office-host.service';
import { ActionItemConversion, OutlookAddinApiService, ProjectConversion } from './outlook-addin-api.service';

describe('OutlookAddinApiService (WO-2026-13 O-6, O-6-02)', () => {
  const BASE = `${environment.apiUrl}/outlook-addin`;
  const EMAIL = { internetMessageId: '<m-1@ku-sample.invalid>' };

  function setup(platform: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: OfficeHostService, useValue: { platform: signal(platform) } },
      ],
    });
    return { api: TestBed.inject(OutlookAddinApiService), http: TestBed.inject(HttpTestingController) };
  }

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  async function payloadOf(body: unknown): Promise<Record<string, unknown>> {
    const part = (body as FormData).get('payload');
    return JSON.parse(typeof part === 'string' ? part : await (part as Blob).text());
  }

  it('asks for the e-mail\'s records with a POST: the message id in the body, nothing in the address (owner decision 1)', () => {
    const { api, http } = setup('PC');
    let records: unknown;
    api.links(EMAIL.internetMessageId).subscribe(r => (records = r));
    const req = http.expectOne(`${BASE}/links`);
    expect(req.request.method).toBe('POST');
    expect(req.request.params.keys()).toEqual([]);
    expect(req.request.urlWithParams).toBe(`${BASE}/links`);
    expect(req.request.body).toEqual({ internetMessageId: EMAIL.internetMessageId });
    req.flush({ success: true, data: null });
    expect(records).toEqual([]);
  });

  it('asks for the assignee pool with a POST: the place and the e-mail\'s addresses in the body, nothing in the address (O-6-02)', () => {
    const { api, http } = setup('PC');
    const emails = ['sara@ku-sample.invalid', 'omar@ku-sample.invalid; mariam@ku-sample.invalid'];
    let pool: unknown;
    api.assignees({ workspaceId: 'ws-1' }, emails).subscribe(r => (pool = r));
    api.assignees({ projectId: 'p-1' }, []).subscribe();
    const [byWorkspace, byProject] = http.match(`${BASE}/targets/assignees`);
    for (const req of [byWorkspace, byProject]) {
      expect(req.request.method).toBe('POST');
      expect(req.request.params.keys()).toEqual([]);
      expect(req.request.urlWithParams).toBe(`${BASE}/targets/assignees`);
    }
    expect(byWorkspace.request.body).toEqual({ workspaceId: 'ws-1', emails });
    expect(byProject.request.body).toEqual({ projectId: 'p-1', emails: [] });
    byWorkspace.flush({ success: true, data: null });
    byProject.flush({ success: true, data: { pool: [], addresses: [] } });
    expect(pool).toEqual({ pool: [], addresses: [] });
  });

  it('sends the Office platform as "client" beside the e-mail on both conversions', async () => {
    const { api, http } = setup('OfficeOnline');
    api.convertActionItem({ title: 'T', email: EMAIL } as unknown as ActionItemConversion, []).subscribe();
    api.convertProject({ name: 'P', email: EMAIL } as unknown as ProjectConversion).subscribe();
    const item = http.expectOne(`${BASE}/action-items`);
    const project = http.expectOne(`${BASE}/projects`);
    expect(await payloadOf(item.request.body)).toEqual({ title: 'T', email: EMAIL, client: 'OfficeOnline' });
    expect(await payloadOf(project.request.body)).toEqual({ name: 'P', email: EMAIL, client: 'OfficeOnline' });
    item.flush({ success: true, data: {} });
    project.flush({ success: true, data: {} });
  });

  it('leaves "client" out when Office reported no platform', async () => {
    const { api, http } = setup(null);
    api.convertActionItem({ title: 'T', email: EMAIL } as unknown as ActionItemConversion, []).subscribe();
    const item = http.expectOne(`${BASE}/action-items`);
    expect(await payloadOf(item.request.body)).toEqual({ title: 'T', email: EMAIL });
    item.flush({ success: true, data: {} });
  });
});
