import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../environments/environment';
import { ActionPriority } from '../core/models/action-item.model';
import { cm2 } from '../shared/testing/cm2-fixtures';
import { CommitteeInboxService } from './committee-inbox.service';

describe('CommitteeInboxService (WO-2026-15 CM-2)', () => {
  const BASE = `${environment.apiBaseUrl}/committee-inbox`;
  let service: CommitteeInboxService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CommitteeInboxService);
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  it('reads the count and a page of the inbox from the inbox routes', () => {
    let count: unknown;
    service.count().subscribe(c => (count = c));
    http.expectOne(`${BASE}/count`).flush(cm2().countThree);
    expect(count).toEqual({ count: 3, available: true });

    let total = 0;
    service.list(2).subscribe(p => (total = p.totalCount));
    const req = http.expectOne(r => r.url === BASE);
    expect(req.request.params.get('page')).toBe('2');
    expect(req.request.params.has('pageSize')).toBeFalse();
    req.flush(cm2().pageMany2);
    expect(total).toBe(23);
  });

  it('asks for the places only on the inbox\'s own target routes', () => {
    const f = cm2();
    service.workspaceTargets().subscribe();
    http.expectOne(`${BASE}/targets/workspaces`).flush(f.workspaceTargets);

    service.projectTargets('net', 2).subscribe();
    const projects = http.expectOne(r => r.url === `${BASE}/targets/projects`);
    expect(projects.request.params.get('search')).toBe('net');
    expect(projects.request.params.get('page')).toBe('2');
    projects.flush(f.projectTargets);

    service.projectTargets('', 1).subscribe();
    const unsearched = http.expectOne(r => r.url === `${BASE}/targets/projects`);
    expect(unsearched.request.params.has('search')).toBeFalse();
    unsearched.flush(f.projectTargets);

    service.milestones(f.ids.p1).subscribe();
    http.expectOne(`${BASE}/targets/projects/${f.ids.p1}/milestones`).flush(f.milestones);

    service.assignees({ workspaceId: f.ids.ws1 }).subscribe();
    const ws = http.expectOne(r => r.url === `${BASE}/targets/assignees`);
    expect(ws.request.params.get('workspaceId')).toBe(f.ids.ws1);
    expect(ws.request.params.has('projectId')).toBeFalse();
    ws.flush(f.assigneesWorkspace);

    service.assignees({ projectId: f.ids.p1 }).subscribe();
    const pr = http.expectOne(r => r.url === `${BASE}/targets/assignees`);
    expect(pr.request.params.get('projectId')).toBe(f.ids.p1);
    expect(pr.request.params.has('workspaceId')).toBeFalse();
    pr.flush(f.assigneesProject);
  });

  it('posts convert and dismiss to the row\'s address; an empty reason sends none', () => {
    const body = { workspaceId: 'ws', title: 'T', description: '', startDate: null, dueDate: '2026-12-17', priority: ActionPriority.Low, assigneeIds: [] };
    service.convert(101, body).subscribe();
    const convert = http.expectOne(`${BASE}/101/convert`);
    expect(convert.request.method).toBe('POST');
    expect(convert.request.body).toEqual(body);
    convert.flush(cm2().converted, { status: 201, statusText: 'Created' });

    service.dismiss(102, '  Not for me ').subscribe();
    const dismiss = http.expectOne(`${BASE}/102/dismiss`);
    expect(dismiss.request.method).toBe('POST');
    expect(dismiss.request.body).toEqual({ reason: 'Not for me' });
    dismiss.flush(null, { status: 204, statusText: 'No Content' });

    service.dismiss(103, '   ').subscribe();
    const none = http.expectOne(`${BASE}/103/dismiss`);
    expect(none.request.body).toEqual({});
    none.flush(null, { status: 204, statusText: 'No Content' });
  });

  it('reads the committee origin of an action item', () => {
    service.origin('abc').subscribe();
    http.expectOne(`${environment.apiBaseUrl}/action-items/abc/committee-origin`).flush(cm2().origin);
  });

  describe('isOpen — is a row still open? (read from the list itself, after a 404 / 409)', () => {
    it('stops at the page that holds the row', () => {
      let state: unknown;
      service.isOpen(101).subscribe(s => (state = s));
      const first = http.expectOne(r => r.url === BASE);
      expect(first.request.params.get('pageSize')).toBe(String(cm2().limits.maxPageSize));
      first.flush(cm2().pageMaxAll);
      expect(state).toEqual({ open: true, totalCount: 23, available: true });
    });

    it('reads every page before it says a row is gone', () => {
      const f = cm2();
      // 23 rows over pages of 20 and 3 (as if the server's page were 20): row 150 is on neither.
      let state: { open: boolean } | undefined;
      service.isOpen(150).subscribe(s => (state = s));
      http.expectOne(r => r.url === BASE && r.params.get('page') === '1').flush(f.pageMany1);
      expect(state).withContext('not before the last page').toBeUndefined();
      http.expectOne(r => r.url === BASE && r.params.get('page') === '2').flush(f.pageMany2);
      expect(state).toEqual({ open: false, totalCount: 23, available: true } as never);
    });

    it('finds a row on a later page', () => {
      const f = cm2();
      const onSecond = f.pageMany2.data.items[0].inboxId;
      let open: boolean | undefined;
      service.isOpen(onSecond).subscribe(s => (open = s.open));
      http.expectOne(r => r.url === BASE && r.params.get('page') === '1').flush(f.pageMany1);
      http.expectOne(r => r.url === BASE && r.params.get('page') === '2').flush(f.pageMany2);
      expect(open).toBeTrue();
    });

    it('an empty inbox: gone, with one request', () => {
      let state: unknown;
      service.isOpen(101).subscribe(s => (state = s));
      http.expectOne(r => r.url === BASE).flush(cm2().pageEmpty);
      expect(state).toEqual({ open: false, totalCount: 0, available: true });
    });
  });
});
