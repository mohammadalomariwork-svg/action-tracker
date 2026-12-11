import { Component, signal } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { environment } from '../../../../environments/environment';
import { errorInterceptor } from '../../../core/interceptors/error.interceptor';
import { ActionSourceName } from '../../../core/models/action-item.model';
import { ToastService } from '../../../core/services/toast.service';
import { CommitteeOriginComponent } from '../committee-origin/committee-origin.component';
// Recorded through the API's own pipeline (scratch recorder test) — not written by hand.
import { Mm5Fixtures, mm5 } from '../../testing/mm5-fixtures';
import { MeetingOriginComponent } from './meeting-origin.component';

@Component({
  standalone: true,
  imports: [CommitteeOriginComponent, MeetingOriginComponent],
  template: `
    <app-committee-origin [actionItemId]="id()" [source]="source()" />
    <app-meeting-origin [actionItemId]="id()" [source]="source()" />
  `,
})
class HostComponent {
  readonly id = signal<string | null>(null);
  readonly source = signal<ActionSourceName | null>('meeting');
}

// WO-2026-14 MM-5: "From meeting" on the action item page, after the e-mail and committee lines. A Meeting item may
// come from a committee or from minutes: both lines ask, and neither toasts when it finds nothing.
describe('MeetingOriginComponent (WO-2026-14 MM-5)', () => {
  const API = environment.apiBaseUrl;
  let F: Mm5Fixtures;
  let f: ComponentFixture<HostComponent>;
  let http: HttpTestingController;
  let toast: jasmine.SpyObj<ToastService>;

  beforeEach(() => {
    F = mm5();
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ToastService, useValue: toast },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    f = TestBed.createComponent(HostComponent);
  });

  afterEach(() => http.verify());

  const host = () => f.nativeElement as HTMLElement;
  const text = (node: Element | null) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const afterToastTask = () => new Promise<void>(r => setTimeout(r));

  function show(id: string, source: ActionSourceName | null = 'meeting'): void {
    f.componentInstance.id.set(id);
    f.componentInstance.source.set(source);
    f.detectChanges();
  }

  it('names the meeting and links to it on its project — text only', async () => {
    show(F.ids.createdItem);
    http.expectOne(`${API}/action-items/${F.ids.createdItem}/committee-origin`)
      .flush(F.itemCommitteeNone, { status: 404, statusText: 'Not Found' });
    http.expectOne(`${API}/action-items/${F.ids.createdItem}/meeting`).flush(F.itemMeeting);
    f.detectChanges();
    await afterToastTask();
    const line = host().querySelector('#meeting-origin')!;
    expect(text(line)).toBe('From meeting — Steering committee 12, Meeting no. 12/2026, 1 Dec 2026, Action 5');
    const a = line.querySelector('a')!;
    expect(a.getAttribute('href')).toBe(`/projects/${F.ids.project}/meetings/${F.ids.meeting}`);
    expect(a.getAttribute('dir')).toBe('auto');
    expect(host().querySelector('#committee-origin')).toBeNull();
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('draws nothing and toasts nothing when neither lookup finds the item', async () => {
    show(F.ids.manualItem);
    http.expectOne(`${API}/action-items/${F.ids.manualItem}/committee-origin`)
      .flush(F.itemCommitteeNone, { status: 404, statusText: 'Not Found' });
    http.expectOne(`${API}/action-items/${F.ids.manualItem}/meeting`)
      .flush(F.itemMeetingNone, { status: 404, statusText: 'Not Found' });
    f.detectChanges();
    await afterToastTask();
    expect(host().querySelector('#meeting-origin')).toBeNull();
    expect(host().querySelector('#committee-origin')).toBeNull();
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('draws nothing and toasts nothing when the lookup fails', async () => {
    show(F.ids.createdItem);
    http.expectOne(`${API}/action-items/${F.ids.createdItem}/committee-origin`).flush({}, { status: 500, statusText: 'x' });
    http.expectOne(`${API}/action-items/${F.ids.createdItem}/meeting`).flush({}, { status: 500, statusText: 'x' });
    f.detectChanges();
    await afterToastTask();
    expect(host().querySelector('#meeting-origin')).toBeNull();
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('asks nothing for an item whose source is not Meeting', () => {
    show(F.ids.manualItem, 'manual');
    http.expectNone(r => r.url.endsWith('/meeting') || r.url.endsWith('/committee-origin'));
    expect(host().querySelector('#meeting-origin')).toBeNull();
  });
});
