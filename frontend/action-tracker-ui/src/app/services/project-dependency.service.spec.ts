import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { ProjectDependencyService } from './project-dependency.service';
import { environment } from '../../environments/environment';

// WO-2026-12 F-4: the dependency routes, and `latest` (what the project Gantt draws its arrows from).
describe('ProjectDependencyService (WO-2026-12 F-4)', () => {
  let service: ProjectDependencyService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/projects/P1/dependencies`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ProjectDependencyService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list keeps the last list loaded in latest', () => {
    expect(service.latest()).toBeNull();
    service.list('P1').subscribe();
    const list = { projectId: 'P1', needs: [], neededBy: [], inside: [], canAdd: true };
    http.expectOne({ method: 'GET', url: base }).flush({ success: true, data: list });
    expect(service.latest()).toEqual(list);
  });

  it('candidates sends the search trimmed, and none when empty', () => {
    service.candidates('P1', '  prj-2 ').subscribe();
    const r = http.expectOne(req => req.method === 'GET' && req.url === `${base}/candidates`);
    expect(r.request.params.get('search')).toBe('prj-2');
    r.flush({ data: null });
    service.candidates('P1', '   ').subscribe();
    const r2 = http.expectOne(req => req.url === `${base}/candidates`);
    expect(r2.request.params.has('search')).toBeFalse();
    r2.flush({ data: null });
  });

  it('adds to the route\u2019s project and removes by id', () => {
    service.create('P1', { predecessorProjectId: 'B' }).subscribe();
    const c = http.expectOne({ method: 'POST', url: base });
    expect(c.request.body).toEqual({ predecessorProjectId: 'B' });
    c.flush({ data: null });
    service.delete('P1', 'D1').subscribe();
    http.expectOne({ method: 'DELETE', url: `${base}/D1` }).flush(null);
  });
});
