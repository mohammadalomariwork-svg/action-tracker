import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { PlanningPeriodService } from './planning-period.service';
import { environment } from '../../environments/environment';

// WO-2026-12 F-4: the planning-period routes (admin list / CRUD, and one project's periods).
describe('PlanningPeriodService (WO-2026-12 F-4)', () => {
  let service: PlanningPeriodService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/planning-periods`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(PlanningPeriodService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('lists with the window and the deleted ones only when asked', () => {
    service.getAll().subscribe();
    const all = http.expectOne(req => req.method === 'GET' && req.url === base);
    expect(all.request.params.keys()).toEqual([]);
    all.flush({ data: [] });
    service.getAll({ from: '2031-01-01', to: '2031-12-31', includeDeleted: true }).subscribe();
    const some = http.expectOne(req => req.url === base);
    expect(some.request.params.get('from')).toBe('2031-01-01');
    expect(some.request.params.get('to')).toBe('2031-12-31');
    expect(some.request.params.get('includeDeleted')).toBe('true');
    some.flush({ data: [] });
  });

  it('creates, updates, deletes and restores', () => {
    const body = { name: 'Freeze', startDate: '2031-01-01', endDate: '2031-01-02', kind: 'freeze' as const, workCalendarId: null, isActive: true };
    service.create(body).subscribe();
    expect(http.expectOne({ method: 'POST', url: base }).request.body).toEqual(body);
    service.update('X', body).subscribe();
    http.expectOne({ method: 'PUT', url: `${base}/X` }).flush({ data: null });
    service.delete('X').subscribe();
    http.expectOne({ method: 'DELETE', url: `${base}/X` }).flush(null);
    service.restore('X').subscribe();
    http.expectOne({ method: 'PATCH', url: `${base}/X/restore` }).flush({ data: null });
  });

  it('reads one project\u2019s periods through the project, with the window', () => {
    service.forProject('P1', { from: '2030-01-01', to: '2031-01-01' }).subscribe();
    const r = http.expectOne(req => req.method === 'GET' && req.url === `${environment.apiBaseUrl}/projects/P1/planning-periods`);
    expect(r.request.params.get('from')).toBe('2030-01-01');
    expect(r.request.params.get('to')).toBe('2031-01-01');
    r.flush({ data: [] });
  });
});
