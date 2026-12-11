import { Component } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, convertToParamMap, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { environment } from '../../../environments/environment';
import { errorInterceptor } from '../../core/interceptors/error.interceptor';
import { ToastService } from '../../core/services/toast.service';
// Recorded through the API's own pipeline (scratch recorder test) — not written by hand.
import { Mm5Fixtures, mm5 } from '../../shared/testing/mm5-fixtures';
import { meetingLinkChanged, meetingLinkGuard } from './meeting-link.guard';

@Component({ standalone: true, template: '<p>project page</p>' })
class ProjectPageStub {}

@Component({ standalone: true, template: '<p>review page</p>' })
class ReviewPageStub {}

// WO-2026-14 MM-5: the server's meeting link (`/projects/{id}?view=meetings&meeting={id}` — the import notification,
// the item's meeting) opens the review once the minutes have been read; otherwise the project page's Meetings view.
describe('meetingLinkGuard (WO-2026-14 MM-5)', () => {
  const API = environment.apiBaseUrl;
  let F: Mm5Fixtures;
  let http: HttpTestingController;
  let toast: jasmine.SpyObj<ToastService>;
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    F = mm5();
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'projects/:projectId/meetings/:meetingId', component: ReviewPageStub },
          { path: 'projects/:id', component: ProjectPageStub, canActivate: [meetingLinkGuard], runGuardsAndResolvers: meetingLinkChanged },
        ]),
        { provide: ToastService, useValue: toast },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => http.verify());

  const url = () => TestBed.inject(Router).url;
  const link = (meeting: string) => `/projects/${F.ids.project}?view=meetings&meeting=${meeting}`;

  async function go(address: string, answer?: { body: object; status?: number }): Promise<void> {
    const nav = harness.navigateByUrl(address);
    await Promise.resolve();
    if (answer) {
      const meeting = new URL(address, 'http://x').searchParams.get('meeting')!;
      const req = http.expectOne(`${API}/projects/${F.ids.project}/meetings/${meeting}`);
      if (answer.status) req.flush(answer.body, { status: answer.status, statusText: 'x' });
      else req.flush(answer.body);
    }
    await nav;
    await new Promise<void>(r => setTimeout(r));   // the interceptor's toast task, when there is one
  }

  it('opens the review of a meeting ready for review', async () => {
    await go(link(F.ids.meeting), { body: F.detail });
    expect(url()).toBe(`/projects/${F.ids.project}/meetings/${F.ids.meeting}`);
  });

  it('opens the review of a completed meeting', async () => {
    await go(link(F.ids.meeting), { body: F.detailCompleted });
    expect(url()).toBe(`/projects/${F.ids.project}/meetings/${F.ids.meeting}`);
  });

  it('keeps the project page for a meeting still being read or failed', async () => {
    await go(link(F.ids.processing), { body: F.detailProcessing });
    expect(url()).toBe(link(F.ids.processing));
    await go(link(F.ids.failed), { body: F.detailFailed });
    expect(url()).toBe(link(F.ids.failed));
  });

  it('keeps the project page, without a toast, for a meeting that cannot be read (hidden, removed, made up)', async () => {
    await go(link(F.ids.madeUp), { body: F.detailNotFound, status: 404 });
    expect(url()).toBe(link(F.ids.madeUp));
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('asks nothing without a meeting, or for one that is not an id', async () => {
    await go(`/projects/${F.ids.project}?view=gantt`);
    await go(`/projects/${F.ids.project}?view=meetings&meeting=%3Cscript%3E`);
    expect(url()).toContain('/projects/');
  });

  it('runs again only when the address names another meeting or project — never on a view switch', () => {
    const snap = (id: string, q: Record<string, string>) =>
      ({ paramMap: convertToParamMap({ id }), queryParamMap: convertToParamMap(q) }) as never;
    expect(meetingLinkChanged(snap('P', { view: 'meetings', meeting: 'M' }), snap('P', { view: 'gantt', meeting: 'M' }))).toBeFalse();
    expect(meetingLinkChanged(snap('P', { view: 'gantt' }), snap('P', { view: 'list' }))).toBeFalse();
    expect(meetingLinkChanged(snap('P', { view: 'meetings' }), snap('P', { view: 'meetings', meeting: 'M' }))).toBeTrue();
    expect(meetingLinkChanged(snap('P', { meeting: 'M' }), snap('Q', { meeting: 'M' }))).toBeTrue();
  });
});
